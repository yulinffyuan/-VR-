using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// Wanders to random points on a baked NavMesh and replans locally when nearby
/// colliders get too close. Other NavMeshAgents are also handled by Unity's
/// built-in agent avoidance.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class ChatGPTWanderAvoidance : MonoBehaviour
{
    [Header("Wander area")]
    [SerializeField] private Transform wanderCenter;
    [SerializeField, Min(0.5f)] private float wanderRadius = 8f;
    [SerializeField, Min(0.1f)] private float minPauseAtDestination = 1f;
    [SerializeField, Min(0.1f)] private float maxPauseAtDestination = 3f;
    [SerializeField, Min(1)] private int destinationAttempts = 12;

    [Header("Animator")]
    [SerializeField] private string speedFloatParam = "Speed";
    [SerializeField] private string talkingBoolParam = "IsTalking";
    [SerializeField, Min(0.1f)] private float animSpeedDamp = 8f;

    [Header("Dialogue facing")]
    [SerializeField] private bool facePlayerDuringDialogue = true;
    [SerializeField] private bool facePlayerWhenApproaching = false;
    [SerializeField, Min(0f)] private float noticeRadius = 3.5f;
    [SerializeField] private bool returnToInitialRotation = true;
    [SerializeField, Min(0f)] private float postDialogueWaitTime = 1f;
    [SerializeField, Min(0f)] private float resumeWalkAngleThreshold = 5f;
    [SerializeField, Min(0.1f)] private float turnSpeed = 5f;
    [SerializeField] private float modelYawOffset;

    [Header("Collider avoidance")]
    [SerializeField, Min(0.1f)] private float detectionRadius = 2f;
    [SerializeField, Min(0.1f)] private float keepAwayDistance = 1.1f;
    [SerializeField, Min(0.1f)] private float replanInterval = 0.35f;
    [SerializeField, Min(0.1f)] private float avoidanceStepDistance = 1.5f;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField] private QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Ignore;

    [Header("Agent")]
    [SerializeField, Min(0.1f)] private float normalSpeed = 1.5f;
    [SerializeField, Min(0.1f)] private float cautiousSpeed = 0.8f;
    [SerializeField, Min(0.1f)] private float arrivalDistance = 0.45f;

    private const int MaxNearbyColliders = 64;
    private readonly Collider[] nearbyColliders = new Collider[MaxNearbyColliders];
    private NavMeshAgent agent;
    private Animator animator;
    private InteractableObject interactable;
    private Transform playerCamera;
    private Vector3 currentWanderGoal;
    private bool hasWanderGoal;
    private bool isTalking;
    private bool isRecoveringFromDialogue;
    private Quaternion initialRotation;
    private Quaternion preDialogueRotation;
    private float talkingStartTime = -99f;
    private float postDialogueWaitTimer;
    private float smoothedMoveSpeed;
    private int speedHash;
    private int talkingHash;
    private float nextReplanTime;
    private float pauseUntil;
    private float originalStoppingDistance;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        interactable = GetComponent<InteractableObject>();
        initialRotation = transform.rotation;
        preDialogueRotation = initialRotation;
        speedHash = Animator.StringToHash(speedFloatParam);
        talkingHash = Animator.StringToHash(talkingBoolParam);
        originalStoppingDistance = agent.stoppingDistance;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agent.autoRepath = true;

        if (interactable != null && interactable.onInteract != null && !HasPersistentStartTalkingListener())
            interactable.onInteract.AddListener(StartTalking);
    }

    private void OnDestroy()
    {
        if (interactable != null && interactable.onInteract != null)
            interactable.onInteract.RemoveListener(StartTalking);
    }

    private void Start()
    {
        if (Camera.main != null)
            playerCamera = Camera.main.transform;

        if (!agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, agent.areaMask))
                agent.Warp(hit.position);
        }

        if (agent.isOnNavMesh)
            PickWanderGoal();
        else
            Debug.LogWarning($"[{nameof(ChatGPTWanderAvoidance)}] {name} is not on a NavMesh.", this);
    }

    private void Update()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (isTalking && Time.unscaledTime - talkingStartTime > 0.1f && !DialogueManager.IsDialogueOpen)
            StopTalking();

        int count = Physics.OverlapSphereNonAlloc(
            transform.position, detectionRadius, nearbyColliders, obstacleLayers, triggerInteraction);
        Vector3 avoidance = CalculateAvoidance(count, out float nearestDistance);

        // Slow down as nearby collider bounds enter the personal-space radius.
        float caution = Mathf.InverseLerp(detectionRadius, keepAwayDistance, nearestDistance);
        var perception = CannabisPerceptionController.Active;
        agent.speed = Mathf.Lerp(normalSpeed, cautiousSpeed, caution) * (perception ? perception.MotionRate : 1f);
        agent.stoppingDistance = originalStoppingDistance;

        UpdateDialogueAndAnimation();

        if (Time.time >= nextReplanTime)
        {
            nextReplanTime = Time.time + replanInterval;
            if (!isTalking && !isRecoveringFromDialogue && avoidance.sqrMagnitude > 0.001f)
                TryReplanAroundObstacle(avoidance);
        }

        if (isTalking || isRecoveringFromDialogue || Time.time < pauseUntil)
            return;

        if (!hasWanderGoal)
        {
            PickWanderGoal();
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= Mathf.Max(arrivalDistance, agent.stoppingDistance))
        {
            pauseUntil = Time.time + Random.Range(minPauseAtDestination, Mathf.Max(minPauseAtDestination, maxPauseAtDestination));
            hasWanderGoal = false;
            return;
        }

        // Restore the chosen wander point after the short local avoidance detour.
        if (avoidance.sqrMagnitude < 0.001f && agent.hasPath && Vector3.Distance(agent.destination, currentWanderGoal) > 0.2f)
            agent.SetDestination(currentWanderGoal);
    }

    private void UpdateDialogueAndAnimation()
    {
        if (isTalking)
            agent.isStopped = true;
        else if (isRecoveringFromDialogue)
        {
            agent.isStopped = true;
            if (postDialogueWaitTimer > 0f)
                postDialogueWaitTimer -= Time.deltaTime;
            else if (Quaternion.Angle(transform.rotation, preDialogueRotation) <= resumeWalkAngleThreshold)
            {
                transform.rotation = preDialogueRotation;
                isRecoveringFromDialogue = false;
                agent.isStopped = false;
            }
        }
        else if (agent.isStopped)
            agent.isStopped = false;

        float targetSpeed = (isTalking || isRecoveringFromDialogue) ? 0f : agent.velocity.magnitude;
        smoothedMoveSpeed = Mathf.Lerp(smoothedMoveSpeed, targetSpeed, animSpeedDamp * Time.deltaTime);
        SetAnimatorFloat(speedHash, smoothedMoveSpeed);

        if (playerCamera == null && Camera.main != null)
            playerCamera = Camera.main.transform;

        if (playerCamera == null)
            return;

        Vector3 toPlayer = playerCamera.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;
        bool shouldFacePlayer = (facePlayerDuringDialogue && isTalking)
                             || (facePlayerWhenApproaching && distance <= noticeRadius);

        if (shouldFacePlayer && toPlayer.sqrMagnitude > 0.001f)
        {
            Quaternion lookRotation = Quaternion.LookRotation(toPlayer.normalized)
                                    * Quaternion.Euler(0f, modelYawOffset, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRotation, turnSpeed * Time.deltaTime);
        }
        else if (isTalking || (isRecoveringFromDialogue && postDialogueWaitTimer <= 0f))
            transform.rotation = Quaternion.Slerp(transform.rotation, preDialogueRotation, turnSpeed * Time.deltaTime);
        else if (!hasWanderGoal && returnToInitialRotation)
            transform.rotation = Quaternion.Slerp(transform.rotation, initialRotation, turnSpeed * Time.deltaTime);
    }

    /// <summary>Hook this up to an InteractableObject or UnityEvent to begin the NPC dialogue pose.</summary>
    public void StartTalking()
    {
        if (!isTalking && !isRecoveringFromDialogue)
            preDialogueRotation = transform.rotation;

        isTalking = true;
        isRecoveringFromDialogue = false;
        talkingStartTime = Time.unscaledTime;
        if (animator != null && HasAnimatorParameter(talkingHash, AnimatorControllerParameterType.Bool))
            animator.SetBool(talkingHash, true);
    }

    /// <summary>Can be called by a UnityEvent when dialogue ends; otherwise closure is detected automatically.</summary>
    public void StopTalking()
    {
        isTalking = false;
        if (animator != null && HasAnimatorParameter(talkingHash, AnimatorControllerParameterType.Bool))
            animator.SetBool(talkingHash, false);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            isRecoveringFromDialogue = true;
            postDialogueWaitTimer = postDialogueWaitTime;
        }
    }

    private void SetAnimatorFloat(int hash, float value)
    {
        if (animator != null && HasAnimatorParameter(hash, AnimatorControllerParameterType.Float))
            animator.SetFloat(hash, value);
    }

    private bool HasAnimatorParameter(int hash, AnimatorControllerParameterType type)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;

        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hash && parameters[i].type == type)
                return true;
        }
        return false;
    }

    private bool HasPersistentStartTalkingListener()
    {
        int listenerCount = interactable.onInteract.GetPersistentEventCount();
        for (int i = 0; i < listenerCount; i++)
        {
            if (interactable.onInteract.GetPersistentTarget(i) == this
                && interactable.onInteract.GetPersistentMethodName(i) == nameof(StartTalking))
                return true;
        }
        return false;
    }

    private Vector3 CalculateAvoidance(int count, out float nearestDistance)
    {
        Vector3 push = Vector3.zero;
        Vector3 origin = transform.position;
        nearestDistance = detectionRadius;

        for (int i = 0; i < count; i++)
        {
            Collider other = nearbyColliders[i];
            if (other == null || other.transform == transform || other.transform.IsChildOf(transform))
                continue;

            // ClosestPoint logs a physics warning every frame for non-convex room meshes.
            // Use bounds outside those meshes and let the baked NavMesh handle their interior.
            Vector3 closest;
            if (other is BoxCollider || other is SphereCollider || other is CapsuleCollider ||
                (other is MeshCollider mesh && mesh.convex))
            {
                closest = other.ClosestPoint(origin);
            }
            else
            {
                closest = other.bounds.ClosestPoint(origin);
                if (closest == origin) continue;
            }

            Vector3 away = origin - closest;
            if (Mathf.Abs(away.y) > 0.05f && new Vector2(away.x, away.z).sqrMagnitude < 0.01f)
                continue; // Ignore contacts directly above or below, such as the floor.
            away.y = 0f;
            float distance = away.magnitude;

            // ClosestPoint returns the input point when inside a collider. Use its center then.
            if (distance < 0.001f)
            {
                away = origin - other.bounds.center;
                away.y = 0f;
                distance = away.magnitude;
            }

            if (distance < 0.001f)
                away = transform.right;
            away.y = 0f;
            distance = Mathf.Max(distance, 0.05f);
            nearestDistance = Mathf.Min(nearestDistance, distance);

            if (distance < keepAwayDistance)
            {
                float strength = 1f - distance / keepAwayDistance;
                push += away.normalized * strength;
            }
        }

        return push;
    }

    private void TryReplanAroundObstacle(Vector3 avoidance)
    {
        Vector3 towardGoal = hasWanderGoal ? currentWanderGoal - transform.position : transform.forward;
        towardGoal.y = 0f;
        avoidance.y = 0f;
        if (towardGoal.sqrMagnitude > 0.001f)
            towardGoal.Normalize();

        Vector3 preferred = (avoidance.normalized + towardGoal * 0.35f).normalized;
        float bestScore = float.PositiveInfinity;
        Vector3 bestPoint = transform.position;
        bool found = false;

        // Try several directions around the obstacle and keep the shortest valid NavMesh route.
        for (int i = 0; i < 12; i++)
        {
            float angle = i * 30f;
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * preferred;
            Vector3 candidate = transform.position + direction * avoidanceStepDistance;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, avoidanceStepDistance, agent.areaMask))
                continue;

            NavMeshPath path = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                continue;

            float pathLength = GetPathLength(path);
            float goalProgress = hasWanderGoal ? Vector3.Distance(hit.position, currentWanderGoal) : 0f;
            float score = pathLength + goalProgress * 0.25f - Vector3.Dot(direction, avoidance.normalized) * 0.4f;
            if (score < bestScore)
            {
                bestScore = score;
                bestPoint = hit.position;
                found = true;
            }
        }

        if (found)
            agent.SetDestination(bestPoint);
    }

    private static float GetPathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    private void PickWanderGoal()
    {
        Vector3 center = wanderCenter != null ? wanderCenter.position : transform.position;
        for (int i = 0; i < destinationAttempts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = center + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, agent.areaMask) && agent.SetDestination(hit.position))
            {
                currentWanderGoal = hit.position;
                hasWanderGoal = true;
                return;
            }
        }

        hasWanderGoal = false;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = wanderCenter != null ? wanderCenter.position : transform.position;
        Gizmos.color = new Color(0.1f, 0.75f, 1f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(1f, 0.01f, 1f));
        Gizmos.DrawWireSphere(Vector3.zero, wanderRadius);
        Gizmos.matrix = Matrix4x4.identity;
        Gizmos.DrawSphere(center, 0.12f);

        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.25f);
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
        Gizmos.color = new Color(1f, 0.65f, 0.1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, keepAwayDistance);
        if (hasWanderGoal)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(currentWanderGoal, 0.12f);
        }
    }
}
