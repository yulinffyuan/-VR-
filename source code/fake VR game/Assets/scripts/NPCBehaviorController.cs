using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Animator))]
public class NPCBehaviorController : MonoBehaviour
{
    public enum PatrolMode
    {
        Loop,      // 循環繞圈：0 -> 1 -> 2 -> 0
        PingPong   // 原路折返：0 -> 1 -> 2 -> 1 -> 0
    }

    [Header("Animator 參數名稱（需與 Animator 視窗一致）")]
    public string speedFloatParam = "Speed";
    public string talkingBoolParam = "IsTalking";
    public string talkStyleIntParam = "TalkStyle";
    public string waveTriggerParam = "Wave";

    [Header("自動走路與巡邏設定（需掛載 NavMeshAgent）")]
    public List<Transform> waypoints = new List<Transform>();
    public PatrolMode patrolMode = PatrolMode.Loop;
    public float waitTimeAtWaypoint = 2.5f;
    public float animSpeedDamp = 8f;

    [Header("轉向與對話後恢復行為設定（選填）")]
    [Tooltip("【預設設定】NPC 在「對話進行中」是否轉身面向玩家（若單句台詞有設覆寫則以單句為準）")]
    public bool facePlayerDuringDialogue = true;
    [Tooltip("【選填】非對話期間只要玩家靠近 Notice Radius 內也會轉頭面向玩家")]
    public bool facePlayerWhenApproaching = false;
    [Tooltip("定點 NPC 對話結束後，是否自動轉回一開始站立的預設朝向")]
    public bool returnToInitialRotation = true;
    [Tooltip("行走中的 NPC 對話結束後，先原地停留幾秒再轉回原本方向")]
    public float postDialogueWaitTime = 1.0f;
    [Tooltip("轉回原本方向的角度誤差小於此值（度）時，才開始邁步繼續行走")]
    public float resumeWalkAngleThreshold = 5f;
    public float turnSpeed = 5f;
    public float modelYawOffset = 0f;

    [Header("靠近揮手設定")]
    public bool waveWhenPlayerApproaches = true;
    public float noticeRadius = 3.5f;
    public float waveCooldown = 15f;

    private Animator animator;
    private NavMeshAgent navAgent;
    private Transform playerCamera;
    private Quaternion initialRotation;
    private Quaternion preDialogueRotation;

    private int currentWaypointIndex = 0;
    private int patrolDirection = 1;
    private float waypointWaitTimer = 0f;
    private bool isWaitingAtWaypoint = false;
    private float smoothedMoveSpeed = 0f;

    private bool isThisNpcTalking = false;
    private DialogueFacePlayerMode currentLineFaceOverride = DialogueFacePlayerMode.FollowNPCSetting;
    private bool isRecoveringFromDialogue = false;
    private float postDialogueWaitTimer = 0f;
    private float talkingStartTime = -99f;
    private bool hasWavedRecently = false;
    private float lastWaveTime = -99f;

    private int speedHash;
    private int talkingHash;
    private int talkStyleHash;
    private int waveHash;

    void Awake()
    {
        animator = GetComponent<Animator>();
        navAgent = GetComponent<NavMeshAgent>();
        initialRotation = transform.rotation;
        preDialogueRotation = transform.rotation;

        speedHash = Animator.StringToHash(speedFloatParam);
        talkingHash = Animator.StringToHash(talkingBoolParam);
        talkStyleHash = Animator.StringToHash(talkStyleIntParam);
        waveHash = Animator.StringToHash(waveTriggerParam);

        InteractableObject interactable = GetComponent<InteractableObject>();
        if (interactable != null && !HasPersistentStartTalkingListener(interactable))
        {
            interactable.onInteract.AddListener(StartTalking);
        }
    }

    void Start()
    {
        if (Camera.main != null)
            playerCamera = Camera.main.transform;

        if (HasValidPatrolSetup())
        {
            MoveToCurrentWaypoint();
        }
    }

    // 遠處的組員輪流交談時，環境字幕不會開啟一般對話框。
    internal bool SpeakingInBackground { get; set; }

    void Update()
    {
        if (!SpeakingInBackground && isThisNpcTalking && (Time.unscaledTime - talkingStartTime > 0.1f) && !DialogueManager.IsDialogueOpen)
        {
            StopTalking();
        }

        UpdatePatrolAndLocomotion();

        if (playerCamera == null) return;

        Vector3 toPlayer = playerCamera.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        // 計算對話期間的有效面向狀態（單句覆寫 > NPC 自身設定，完全由同一處控制旋轉，零衝突）
        bool effectiveDialogueFacing = facePlayerDuringDialogue;
        if (currentLineFaceOverride == DialogueFacePlayerMode.FacePlayer)
            effectiveDialogueFacing = true;
        else if (currentLineFaceOverride == DialogueFacePlayerMode.DoNotFacePlayer)
            effectiveDialogueFacing = false;

        bool shouldFacePlayer = (effectiveDialogueFacing && isThisNpcTalking)
                             || (facePlayerWhenApproaching && distance <= noticeRadius);

        if (shouldFacePlayer)
        {
            if (toPlayer.sqrMagnitude > 0.001f)
            {
                Quaternion lookRot = Quaternion.LookRotation(toPlayer.normalized) * Quaternion.Euler(0f, modelYawOffset, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, turnSpeed * Time.deltaTime);
            }
        }
        else if (isThisNpcTalking)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, preDialogueRotation, turnSpeed * Time.deltaTime);
        }
        else if (isRecoveringFromDialogue)
        {
            if (postDialogueWaitTimer <= 0f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, preDialogueRotation, turnSpeed * Time.deltaTime);
            }
        }
        else if (!HasValidPatrolSetup() && returnToInitialRotation)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, initialRotation, turnSpeed * Time.deltaTime);
        }

        if (waveWhenPlayerApproaches)
        {
            bool isStandingStill = smoothedMoveSpeed < 0.15f;
            if (!isThisNpcTalking && !isRecoveringFromDialogue && isStandingStill && distance <= noticeRadius)
            {
                if (!hasWavedRecently && Time.time - lastWaveTime >= waveCooldown)
                {
                    TriggerSafe(waveHash);
                    hasWavedRecently = true;
                    lastWaveTime = Time.time;
                }
            }
            else if (distance > noticeRadius * 1.3f)
            {
                hasWavedRecently = false;
            }
        }
    }

    private void UpdatePatrolAndLocomotion()
    {
        if (!HasValidPatrolSetup())
        {
            smoothedMoveSpeed = Mathf.Lerp(smoothedMoveSpeed, 0f, animSpeedDamp * Time.deltaTime);
            SetFloatSafe(speedHash, smoothedMoveSpeed);
            return;
        }

        if (isThisNpcTalking)
        {
            if (!navAgent.isStopped)
                navAgent.isStopped = true;
        }
        else if (isRecoveringFromDialogue)
        {
            if (!navAgent.isStopped)
                navAgent.isStopped = true;

            if (postDialogueWaitTimer > 0f)
            {
                postDialogueWaitTimer -= Time.deltaTime;
            }
            else
            {
                float angleDiff = Quaternion.Angle(transform.rotation, preDialogueRotation);
                if (angleDiff <= resumeWalkAngleThreshold)
                {
                    transform.rotation = preDialogueRotation;
                    isRecoveringFromDialogue = false;
                    navAgent.isStopped = false;
                }
            }
        }
        else
        {
            if (navAgent.isStopped)
                navAgent.isStopped = false;

            if (!navAgent.pathPending && navAgent.remainingDistance <= navAgent.stoppingDistance)
            {
                if (!isWaitingAtWaypoint)
                {
                    isWaitingAtWaypoint = true;
                    waypointWaitTimer = waitTimeAtWaypoint;
                }
                else
                {
                    waypointWaitTimer -= Time.deltaTime;
                    if (waypointWaitTimer <= 0f)
                    {
                        isWaitingAtWaypoint = false;
                        SelectNextWaypoint();
                        MoveToCurrentWaypoint();
                    }
                }
            }
        }

        bool isStationary = isThisNpcTalking || isRecoveringFromDialogue;
        float targetSpeed = isStationary ? 0f : navAgent.velocity.magnitude;
        smoothedMoveSpeed = Mathf.Lerp(smoothedMoveSpeed, targetSpeed, animSpeedDamp * Time.deltaTime);
        SetFloatSafe(speedHash, smoothedMoveSpeed);
    }

    private bool HasValidPatrolSetup()
    {
        return navAgent != null && navAgent.enabled && navAgent.isOnNavMesh &&
               waypoints != null && waypoints.Count > 0;
    }

    private void MoveToCurrentWaypoint()
    {
        if (!HasValidPatrolSetup()) return;

        Transform target = waypoints[currentWaypointIndex];
        if (target != null)
        {
            navAgent.SetDestination(target.position);
        }
    }

    private void SelectNextWaypoint()
    {
        if (waypoints == null || waypoints.Count <= 1) return;

        if (patrolMode == PatrolMode.Loop)
        {
            currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Count;
        }
        else
        {
            currentWaypointIndex += patrolDirection;
            if (currentWaypointIndex >= waypoints.Count)
            {
                currentWaypointIndex = waypoints.Count - 2;
                patrolDirection = -1;
            }
            else if (currentWaypointIndex < 0)
            {
                currentWaypointIndex = 1;
                patrolDirection = 1;
            }
        }
    }

    public void StartTalking()
    {
        if (!isThisNpcTalking && !isRecoveringFromDialogue)
        {
            preDialogueRotation = transform.rotation;
        }

        isThisNpcTalking = true;
        isRecoveringFromDialogue = false;
        talkingStartTime = Time.unscaledTime;
        SetBoolSafe(talkingHash, true);
    }

    public void ApplyDialogueLine(DialogueLine line, DialogueFacePlayerMode faceModeOverride = DialogueFacePlayerMode.FollowNPCSetting)
    {
        StartTalking();
        currentLineFaceOverride = faceModeOverride;

        if (line == null) return;

        SetIntSafe(talkStyleHash, line.talkAnimIndex);

        if (!string.IsNullOrWhiteSpace(line.animTrigger))
        {
            TriggerSafe(Animator.StringToHash(line.animTrigger));
        }
    }

    public void StopTalking()
    {
        isThisNpcTalking = false;
        currentLineFaceOverride = DialogueFacePlayerMode.FollowNPCSetting;
        SetBoolSafe(talkingHash, false);
        SetIntSafe(talkStyleHash, 0);

        if (HasValidPatrolSetup())
        {
            isRecoveringFromDialogue = true;
            postDialogueWaitTimer = postDialogueWaitTime;
        }
    }

    private void SetFloatSafe(int hash, float value)
    {
        if (animator != null && HasParameter(hash, AnimatorControllerParameterType.Float))
            animator.SetFloat(hash, value);
    }

    private void SetBoolSafe(int hash, bool value)
    {
        if (animator != null && HasParameter(hash, AnimatorControllerParameterType.Bool))
            animator.SetBool(hash, value);
    }

    private void SetIntSafe(int hash, int value)
    {
        if (animator != null && HasParameter(hash, AnimatorControllerParameterType.Int))
            animator.SetInteger(hash, value);
    }

    private void TriggerSafe(int hash)
    {
        if (animator != null && HasParameter(hash, AnimatorControllerParameterType.Trigger))
            animator.SetTrigger(hash);
    }

    private bool HasParameter(int hash, AnimatorControllerParameterType type)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return false;
        var parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hash && parameters[i].type == type)
                return true;
        }
        return false;
    }

    private bool HasPersistentStartTalkingListener(InteractableObject interactable)
    {
        if (interactable.onInteract == null) return false;
        int count = interactable.onInteract.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            if (interactable.onInteract.GetPersistentTarget(i) == this &&
                interactable.onInteract.GetPersistentMethodName(i) == nameof(StartTalking))
            {
                return true;
            }
        }
        return false;
    }
}
