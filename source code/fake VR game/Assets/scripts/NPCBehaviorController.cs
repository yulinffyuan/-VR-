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
    [Tooltip("依序拖入場景中的巡邏路點（Point_01, Point_02...）；留空則維持定點站立")]
    public List<Transform> waypoints = new List<Transform>();
    public PatrolMode patrolMode = PatrolMode.Loop;
    [Tooltip("抵達每個路點後停留幾秒再繼續前進")]
    public float waitTimeAtWaypoint = 2.5f;
    [Tooltip("走路速度參數的平滑過渡速度")]
    public float animSpeedDamp = 8f;

    [Header("轉向與對話後恢復行為設定（選填）")]
    [Tooltip("【選填】勾選後，NPC 在「對話進行中」會轉身面向玩家；取消勾選則對話時保持原本朝向不轉身")]
    public bool facePlayerDuringDialogue = true;
    [Tooltip("【選填】勾選後，非對話期間只要玩家靠近 Notice Radius 內也會轉頭面向玩家")]
    public bool facePlayerWhenApproaching = false;
    [Tooltip("定點 NPC 對話結束後，是否自動轉回一開始站立的預設朝向")]
    public bool returnToInitialRotation = true;
    [Tooltip("行走中的 NPC 對話結束後，先原地停留幾秒再轉回原本方向")]
    public float postDialogueWaitTime = 1.0f;
    [Tooltip("轉回原本方向的角度誤差小於此值（度）時，才開始邁步繼續行走")]
    public float resumeWalkAngleThreshold = 5f;
    public float turnSpeed = 5f;
    [Tooltip("若匯入的 3D 模型正面方向相反（背對玩家），可設為 180 修正")]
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

    void Update()
    {
        // 1. 偵測對話是否已結束
        if (isThisNpcTalking && (Time.unscaledTime - talkingStartTime > 0.1f) && !DialogueManager.IsDialogueOpen)
        {
            StopTalking();
        }

        // 2. 更新巡邏移動、對話後等待與動畫速度
        UpdatePatrolAndLocomotion();

        if (playerCamera == null) return;

        Vector3 toPlayer = playerCamera.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        // 3. 身體朝向控制（依據選填開關決定是否面向玩家）
        bool shouldFacePlayer = (facePlayerDuringDialogue && isThisNpcTalking)
                             || (facePlayerWhenApproaching && distance <= noticeRadius);

        if (shouldFacePlayer)
        {
            if (toPlayer.sqrMagnitude > 0.001f)
            {
                Quaternion lookRot = Quaternion.LookRotation(toPlayer.normalized) * Quaternion.Euler(0f, modelYawOffset, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, turnSpeed * Time.deltaTime);
            }
        }
        else if (isRecoveringFromDialogue)
        {
            if (postDialogueWaitTimer <= 0f)
            {
                if (facePlayerDuringDialogue)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, preDialogueRotation, turnSpeed * Time.deltaTime);
                }
                else
                {
                    // 若對話期間未轉身，等待結束後直接解除恢復狀態
                    isRecoveringFromDialogue = false;
                }
            }
        }
        else if (!HasValidPatrolSetup() && returnToInitialRotation && (facePlayerDuringDialogue || facePlayerWhenApproaching))
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, initialRotation, turnSpeed * Time.deltaTime);
        }

        // 4. 靠近揮手致意（僅在站立停留且非對話/恢復中觸發）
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
                float angleDiff = facePlayerDuringDialogue
                    ? Quaternion.Angle(transform.rotation, preDialogueRotation)
                    : 0f;

                if (angleDiff <= resumeWalkAngleThreshold)
                {
                    if (facePlayerDuringDialogue)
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

    public void ApplyDialogueLine(DialogueLine line)
    {
        StartTalking();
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