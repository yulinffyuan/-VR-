using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using TMPro;

public class BallCatchingChallenge : MonoBehaviour
{
    public enum TaskCompletionMode
    {
        CompleteCurrentStep,
        CompleteSpecificStepIndex
    }

    public enum BallSpeedMode
    {
        BySpeedMetersPerSec,
        ByFixedDuration
    }

    public enum ThrowDistanceMode
    {
        AutoFromNPCToPlayer,
        CustomDistanceFromPlayer,
        FixedRangeFromNPC
    }

    public enum VariableBallMode
    {
        ConstantOnly,
        RandomMix,
        ChangeUpDecelerate,
        LateSurgeAccelerate,
        MidAirHesitation,
        CustomCurve
    }

    [Header("1. 任務連動與完成判定")]
    [Tooltip("對應的視知覺障礙編號（設為 -1 則不限模式皆可啟動）")]
    public int targetDefectId = -1;
    [Tooltip("建議維持 CompleteCurrentStep，接球完成後會直接推進 TaskManager 的當前步驟")]
    public TaskCompletionMode completionMode = TaskCompletionMode.CompleteCurrentStep;
    [Tooltip("僅在 CompleteSpecificStepIndex 模式下生效（0 = 第一步，1 = 第二步）")]
    public int completeStepIndex = 0;
    [Tooltip("需要成功接住幾顆球才算完成任務")]
    public int requiredCatches = 3;

    [Header("2. 基礎球速與扔出距離設定")]
    public BallSpeedMode speedMode = BallSpeedMode.BySpeedMetersPerSec;
    [Tooltip("基礎平均球速（公尺/秒），建議 3.0 ~ 6.0 m/s")]
    [Range(0.8f, 15f)]
    public float ballSpeed = 3.6f;
    [Tooltip("固定飛行秒數（僅在 Speed Mode 設為 ByFixedDuration 時生效）")]
    [Range(0.4f, 6f)]
    public float ballFlightDuration = 2.0f;

    [Space(6)]
    public ThrowDistanceMode distanceMode = ThrowDistanceMode.AutoFromNPCToPlayer;
    [Tooltip("自訂扔出距離（公尺）：在 CustomDistanceFromPlayer 或 FixedRangeFromNPC 模式下生效")]
    [Range(1.5f, 15f)]
    public float throwDistance = 5.0f;
    [Tooltip("拋物線最高弧度（公尺）")]
    public float throwArcHeight = 0.65f;
    [Tooltip("每顆球之間的準備間隔（秒）")]
    public float intervalBetweenThrows = 2.0f;

    [Header("3. 變速球設定（Variable Speed）")]
    public VariableBallMode variableSpeedMode = VariableBallMode.RandomMix;
    [Range(0f, 1f)]
    public float speedVariationIntensity = 0.75f;
    public AnimationCurve customSpeedCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    public bool showPitchTypeHint = false;

    [Header("4. 角色動畫連動（NPC 丟球 ＋ 完成慶祝）")]
    public Animator npcAnimator;
    public string npcThrowTrigger = "Throw";
    [Range(0f, 2.0f)]
    public float throwReleaseDelay = 0.45f;
    public string npcCelebrateTrigger = "Celebrate";
    public string npcSingleCatchTrigger = "";
    public bool npcFacePlayerDuringChallenge = true;
    public float npcModelYawOffset = 0f;

    [Space(6)]
    public Animator playerAnimator;
    public string playerCelebrateTrigger = "Celebrate";

    [Header("5. 球體互動設定（InteractableObject ＋ 觸屏互動鈕支援）")]
    [Tooltip("準心對準飛來的小球時，互動鈕旁顯示的動作文字")]
    public string ballInteractPrompt = "接球";
    [Tooltip("球體互動碰撞半徑倍率（略大於視覺球體，方便在手機與 VR 中瞄準移動中的球）")]
    [Range(1.0f, 2.5f)]
    public float ballInteractColliderScale = 1.45f;
    [Tooltip("取消勾選（預設）：球在射線範圍內皆可點擊互動鈕，需靠目測距離判斷時機（太早按會揮空）；勾選：僅在進入最佳接球距離窗口時才亮起互動鈕")]
    public bool onlyInteractableInCatchWindow = false;
    [Tooltip("允許未完全瞄準球心時，仍可用手把 A 鍵或鍵盤 E/空白鍵接球（觸屏用戶則一律透過互動鈕接球）")]
    public bool allowOffCenterButtonCatch = true;
    [Tooltip("選填：針對特定視知覺障礙覆寫球的互動提示文字")]
    public List<DefectPromptOverride> ballDefectPromptOverrides = new List<DefectPromptOverride>();

    [Header("6. 球體外觀、動態拖尾與生成點")]
    public Transform throwOrigin;
    public GameObject ballPrefab;
    public float ballDiameter = 0.22f;
    public bool addMotionTrail = true;
    public bool randomizeBallScale = false;

    [Header("7. 接球距離窗口與防連點冷卻")]
    public float maxCatchDistance = 1.65f;
    public float minCatchDistance = 0.45f;
    public float missCooldown = 0.65f;

    [Header("8. 提示文字與音效（選填）")]
    public TextMeshProUGUI statusPromptText;
    public AudioSource audioSource;
    public AudioClip throwClip;
    public AudioClip catchSuccessClip;
    public AudioClip catchFailClip;

    [Header("9. 完成挑戰後的對話與自訂事件")]
    public List<DialogueLine> onCompleteDialogue = new List<DialogueLine>();
    public UnityEvent onChallengeCompleted;

    private Camera playerCam;
    private Collider[] playerColliders;
    private ThrownBall activeBall;
    private InteractableObject activeBallInteractable;
    private Coroutine challengeLoopCoroutine;
    private bool isChallengeRunning = false;
    private int currentCatches = 0;
    private float nextAllowedCatchTime = 0f;
    private int lastCatchAttemptFrame = -1;
    private BallSpeedProfile lastPickedProfile = BallSpeedProfile.Constant;

    void Awake()
    {
        if (npcAnimator == null)
            npcAnimator = GetComponentInChildren<Animator>();
    }

    void Start()
    {
        playerCam = Camera.main;
        if (statusPromptText != null)
            statusPromptText.text = string.Empty;

        PlayerMovement pm = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        if (pm != null)
        {
            playerColliders = pm.GetComponentsInChildren<Collider>(true);
            if (playerAnimator == null)
                playerAnimator = pm.GetComponentInChildren<Animator>();
        }
    }

    public void StartChallenge()
    {
        if (isChallengeRunning) return;

        if (targetDefectId >= 0 && PlayerPrefs.GetInt("SelectedDefect", 0) != targetDefectId)
            return;

        if (playerCam == null) playerCam = Camera.main;

        currentCatches = 0;
        isChallengeRunning = true;
        nextAllowedCatchTime = 0f;

        UpdateStatusText($"準備接球！瞄準飛來的球並按互動鍵接球（進度：0 / {requiredCatches}）");

        if (challengeLoopCoroutine != null) StopCoroutine(challengeLoopCoroutine);
        challengeLoopCoroutine = StartCoroutine(ThrowLoop());
    }

    public void StopChallenge()
    {
        isChallengeRunning = false;
        if (challengeLoopCoroutine != null) StopCoroutine(challengeLoopCoroutine);
        CleanupActiveBall();
        UpdateStatusText(string.Empty);
    }

    void Update()
    {
        if (!isChallengeRunning || Time.timeScale == 0f) return;
        if (DialogueManager.IsDialogueOpen) return;

        // 若設定為「僅在接球距離窗口內才允許互動」，即時更新 InteractableObject 狀態
        if (activeBall != null && activeBall.IsFlying && activeBallInteractable != null && onlyInteractableInCatchWindow)
        {
            float dist = activeBall.CurrentDistanceToPlayer;
            bool inWindow = (dist <= maxCatchDistance && dist >= minCatchDistance) && (Time.unscaledTime >= nextAllowedCatchTime);
            activeBallInteractable.SetInteractable(inWindow);
        }

        // 手把 / 鍵盤保底按鍵偵測（若 GazeInteractor 已對準球觸發互動，同幀鎖會自動防止重複判定）
        if (allowOffCenterButtonCatch && WasGamepadOrKeyboardCatchPressed())
        {
            TryCatchActiveBall();
        }
    }

    void LateUpdate()
    {
        if (isChallengeRunning && npcFacePlayerDuringChallenge && !DialogueManager.IsDialogueOpen && playerCam != null)
        {
            Vector3 toPlayer = playerCam.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized) * Quaternion.Euler(0f, npcModelYawOffset, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 6f * Time.deltaTime);
            }
        }
    }

    private bool WasGamepadOrKeyboardCatchPressed()
    {
        if (Gamepad.current != null &&
            (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.rightShoulder.wasPressedThisFrame))
        {
            return true;
        }

        if (Keyboard.current != null &&
            (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            return true;
        }

        return false;
    }

    private IEnumerator ThrowLoop()
    {
        yield return new WaitForSeconds(0.8f);

        while (isChallengeRunning && currentCatches < requiredCatches)
        {
            while (DialogueManager.IsDialogueOpen)
                yield return null;

            TriggerAnimatorSafe(npcAnimator, npcThrowTrigger);

            if (throwReleaseDelay > 0.001f)
            {
                yield return new WaitForSeconds(throwReleaseDelay);
            }

            if (!isChallengeRunning) yield break;

            SpawnAndThrowSingleBall();

            while (activeBall != null && activeBall.IsFlying)
                yield return null;

            if (currentCatches >= requiredCatches)
                break;

            yield return new WaitForSeconds(intervalBetweenThrows);
        }

        if (currentCatches >= requiredCatches)
        {
            CompleteChallenge();
        }
    }

    private BallSpeedProfile PickBallSpeedProfile()
    {
        switch (variableSpeedMode)
        {
            case VariableBallMode.ConstantOnly:
                return BallSpeedProfile.Constant;
            case VariableBallMode.ChangeUpDecelerate:
                return BallSpeedProfile.ChangeUpDecelerate;
            case VariableBallMode.LateSurgeAccelerate:
                return BallSpeedProfile.LateSurgeAccelerate;
            case VariableBallMode.MidAirHesitation:
                return BallSpeedProfile.MidAirHesitation;
            case VariableBallMode.CustomCurve:
                return BallSpeedProfile.CustomCurve;
            case VariableBallMode.RandomMix:
            default:
            {
                BallSpeedProfile[] pool =
                {
                    BallSpeedProfile.Constant,
                    BallSpeedProfile.ChangeUpDecelerate,
                    BallSpeedProfile.LateSurgeAccelerate,
                    BallSpeedProfile.MidAirHesitation
                };

                BallSpeedProfile chosen = pool[Random.Range(0, pool.Length)];
                if (chosen == lastPickedProfile)
                {
                    chosen = pool[(System.Array.IndexOf(pool, chosen) + 1) % pool.Length];
                }
                lastPickedProfile = chosen;
                return chosen;
            }
        }
    }

    private string GetProfileDisplayName(BallSpeedProfile profile)
    {
        switch (profile)
        {
            case BallSpeedProfile.ChangeUpDecelerate: return "減速煞車球";
            case BallSpeedProfile.LateSurgeAccelerate: return "尾勁加速球";
            case BallSpeedProfile.MidAirHesitation: return "空中頓挫球";
            case BallSpeedProfile.CustomCurve: return "自訂變速球";
            default: return "直球";
        }
    }

    private void SpawnAndThrowSingleBall()
    {
        if (playerCam == null) playerCam = Camera.main;
        if (playerCam == null) return;

        Vector3 npcOrigin = throwOrigin != null
            ? throwOrigin.position
            : transform.position + Vector3.up * 1.35f + transform.forward * 0.4f;

        Vector3 toPlayerHorizontal = Vector3.ProjectOnPlane(playerCam.transform.position - npcOrigin, Vector3.up);
        if (toPlayerHorizontal.sqrMagnitude < 0.001f)
        {
            toPlayerHorizontal = Vector3.ProjectOnPlane(playerCam.transform.forward, Vector3.up);
            if (toPlayerHorizontal.sqrMagnitude < 0.001f) toPlayerHorizontal = Vector3.forward;
        }
        Vector3 dirFromNpcToPlayer = toPlayerHorizontal.normalized;

        Vector3 playerCatchTarget = playerCam.transform.position + Vector3.down * 0.22f + dirFromNpcToPlayer * 0.12f;

        Vector3 actualOrigin = npcOrigin;
        Vector3 actualDestination = playerCatchTarget;

        switch (distanceMode)
        {
            case ThrowDistanceMode.CustomDistanceFromPlayer:
            {
                float dist = Mathf.Max(1.0f, throwDistance);
                Vector3 flatDest = new Vector3(playerCatchTarget.x, 0f, playerCatchTarget.z);
                Vector3 spawnXZ = flatDest - dirFromNpcToPlayer * dist;
                actualOrigin = new Vector3(spawnXZ.x, npcOrigin.y, spawnXZ.z);
                actualDestination = playerCatchTarget;
                break;
            }
            case ThrowDistanceMode.FixedRangeFromNPC:
            {
                float dist = Mathf.Max(1.0f, throwDistance);
                actualOrigin = npcOrigin;
                Vector3 flatOrigin = new Vector3(npcOrigin.x, 0f, npcOrigin.z);
                Vector3 targetXZ = flatOrigin + dirFromNpcToPlayer * dist;
                actualDestination = new Vector3(targetXZ.x, playerCatchTarget.y, targetXZ.z);
                break;
            }
            case ThrowDistanceMode.AutoFromNPCToPlayer:
            default:
                actualOrigin = npcOrigin;
                actualDestination = playerCatchTarget;
                break;
        }

        float horizontalDist = Vector3.Distance(
            new Vector3(actualOrigin.x, 0f, actualOrigin.z),
            new Vector3(actualDestination.x, 0f, actualDestination.z)
        );
        float computedDuration = (speedMode == BallSpeedMode.BySpeedMetersPerSec)
            ? Mathf.Max(0.35f, horizontalDist / Mathf.Max(0.5f, ballSpeed))
            : Mathf.Max(0.35f, ballFlightDuration);

        BallSpeedProfile chosenProfile = PickBallSpeedProfile();

        GameObject ballObj;
        if (ballPrefab != null)
        {
            ballObj = Instantiate(ballPrefab, actualOrigin, Quaternion.identity);
        }
        else
        {
            ballObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ballObj.name = $"DepthPerceptionBall_{chosenProfile}";
            Renderer rend = ballObj.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.material.color = new Color(1f, 0.42f, 0.12f);
            }
        }

        float scaleMultiplier = randomizeBallScale ? Random.Range(0.82f, 1.22f) : 1.0f;
        float finalDiameter = ballDiameter * scaleMultiplier;
        ballObj.transform.localScale = Vector3.one * finalDiameter;

        // 配置 Interactable 圖層、防撞碰撞器與 InteractableObject 元件，讓準心與觸屏互動鈕可直接接球
        SetupBallAsInteractable(ballObj);

        if (addMotionTrail && ballObj.GetComponent<TrailRenderer>() == null)
        {
            AttachMotionTrail(ballObj, finalDiameter);
        }

        activeBall = ballObj.GetComponent<ThrownBall>();
        if (activeBall == null)
            activeBall = ballObj.AddComponent<ThrownBall>();

        PlaySound(throwClip);

        string pitchTag = showPitchTypeHint ? $"【{GetProfileDisplayName(chosenProfile)}】" : string.Empty;
        UpdateStatusText($"{pitchTag}球飛過來了！看準距離按互動鍵接球（進度：{currentCatches} / {requiredCatches}）");

        activeBall.Launch(
            actualOrigin,
            actualDestination,
            computedDuration,
            throwArcHeight,
            playerCam.transform,
            chosenProfile,
            speedVariationIntensity,
            customSpeedCurve,
            onMissed: HandleBallMissed
        );
    }

    private void SetupBallAsInteractable(GameObject ballObj)
    {
        // 1. 設定為 Interactable 圖層（支援子物件結構）
        int interactableLayer = LayerMask.NameToLayer("Interactable");
        if (interactableLayer != -1)
        {
            SetLayerRecursively(ballObj, interactableLayer);
        }
        else
        {
            Debug.LogWarning("[BallCatchingChallenge] 找不到名為 'Interactable' 的 Layer，GazeInteractor 可能無法偵測到球體！");
        }

        // 2. 確保有非 Trigger 的 SphereCollider 供 GazeInteractor SphereCast 偵測
        SphereCollider sphereCol = ballObj.GetComponent<SphereCollider>();
        if (sphereCol == null)
        {
            Collider[] existingCols = ballObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < existingCols.Length; i++)
            {
                Destroy(existingCols[i]);
            }
            sphereCol = ballObj.AddComponent<SphereCollider>();
        }
        sphereCol.isTrigger = false;
        sphereCol.radius = 0.5f * ballInteractColliderScale;

        // 3. 忽略球體與玩家角色的物理碰撞，防止球飛到胸口時頂開玩家
        if (playerColliders != null)
        {
            Collider[] ballCols = ballObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < ballCols.Length; i++)
            {
                for (int j = 0; j < playerColliders.Length; j++)
                {
                    if (ballCols[i] != null && playerColliders[j] != null)
                    {
                        Physics.IgnoreCollision(ballCols[i], playerColliders[j], true);
                    }
                }
            }
        }

// 4. 掛載並設定 InteractableObject，將 onInteract 綁定至 TryCatchActiveBall()
     InteractableObject interactable = ballObj.GetComponent<InteractableObject>();
     if (interactable == null)
         interactable = ballObj.AddComponent<InteractableObject>();

     interactable.isInteractable = !onlyInteractableInCatchWindow;
     interactable.defaultPrompt = string.IsNullOrWhiteSpace(ballInteractPrompt) ? "接球" : ballInteractPrompt;
        if (ballDefectPromptOverrides != null && ballDefectPromptOverrides.Count > 0)
        {
            interactable.defectOverrides = new List<DefectPromptOverride>(ballDefectPromptOverrides);
        }

        if (interactable.onInteract == null)
            interactable.onInteract = new UnityEvent();
        interactable.onInteract.RemoveListener(TryCatchActiveBall);
        interactable.onInteract.AddListener(TryCatchActiveBall);

        activeBallInteractable = interactable;
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    private void AttachMotionTrail(GameObject ballObj, float diameter)
    {
        TrailRenderer trail = ballObj.AddComponent<TrailRenderer>();
        trail.time = 0.22f;
        trail.startWidth = diameter * 0.65f;
        trail.endWidth = 0.01f;
        trail.minVertexDistance = 0.03f;

        Shader trailShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (trailShader == null) trailShader = Shader.Find("Sprites/Default");
        if (trailShader != null)
        {
            Material trailMat = new Material(trailShader);
            trailMat.color = new Color(1f, 0.72f, 0.35f, 0.45f);
            trail.material = trailMat;
        }

        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.75f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 1f) },
            new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        trail.colorGradient = grad;
    }

    /// <summary>
    /// 嘗試接住飛行中的球（由 InteractableObject.onInteract 互動鈕、手把 A 鍵或鍵盤觸發）
    /// </summary>
    public void TryCatchActiveBall()
    {
        // 同幀防重複觸發保護
        if (lastCatchAttemptFrame == Time.frameCount) return;
        lastCatchAttemptFrame = Time.frameCount;

        if (!isChallengeRunning || activeBall == null || !activeBall.IsFlying) return;

        if (Time.unscaledTime < nextAllowedCatchTime)
            return;

        float dist = activeBall.CurrentDistanceToPlayer;
        string pitchName = GetProfileDisplayName(activeBall.ActiveProfile);

        if (dist <= maxCatchDistance && dist >= minCatchDistance)
        {
            CleanupActiveBall();

            currentCatches++;
            PlaySound(catchSuccessClip);

            if (currentCatches < requiredCatches)
            {
                TriggerAnimatorSafe(npcAnimator, npcSingleCatchTrigger);
            }

            UpdateStatusText($"✔ 漂亮接住{pitchName}！（距離 {dist:F2}m｜進度：{currentCatches} / {requiredCatches}）");
        }
        else if (dist > maxCatchDistance)
        {
            nextAllowedCatchTime = Time.unscaledTime + missCooldown;
            PlaySound(catchFailClip);
            UpdateStatusText($"✖ 太早出手了！球還在 {dist:F1} 公尺外，等靠近一點再按互動鍵");
        }
        else
        {
            nextAllowedCatchTime = Time.unscaledTime + missCooldown;
            PlaySound(catchFailClip);
            UpdateStatusText("✖ 太慢了！球已經飛過身邊");
        }
    }

    private void CleanupActiveBall()
    {
        if (activeBallInteractable != null)
        {
            activeBallInteractable.SetInteractable(false);
            activeBallInteractable = null;
        }

        if (activeBall != null)
        {
            activeBall.MarkAsCaught();
            Destroy(activeBall.gameObject);
            activeBall = null;
        }
    }

    private void HandleBallMissed(ThrownBall ball)
    {
        string pitchName = ball != null ? GetProfileDisplayName(ball.ActiveProfile) : "球";
        CleanupActiveBall();

        if (isChallengeRunning && currentCatches < requiredCatches)
        {
            PlaySound(catchFailClip);
            UpdateStatusText($"錯過這顆{pitchName}了！準備下一球（進度：{currentCatches} / {requiredCatches}）");
        }
    }

    private void CompleteChallenge()
    {
        isChallengeRunning = false;
        UpdateStatusText("✔ 深度知覺變速接球挑戰完成！");

        TriggerAnimatorSafe(npcAnimator, npcCelebrateTrigger);
        TriggerAnimatorSafe(playerAnimator, playerCelebrateTrigger);

        if (onCompleteDialogue != null && onCompleteDialogue.Count > 0)
        {
            DialogueManager dlgMgr = DialogueManager.Instance != null
                ? DialogueManager.Instance
                : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

            if (dlgMgr != null)
            {
                dlgMgr.StartDialogue(onCompleteDialogue, onComplete: () =>
                {
                    UpdateStatusText(string.Empty);
                    NotifyTaskManagerAndEvents();
                });
                return;
            }
        }

        NotifyTaskManagerAndEvents();
    }

    private void NotifyTaskManagerAndEvents()
    {
        TaskManager taskMgr = TaskManager.Instance != null
            ? TaskManager.Instance
            : FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);

        if (taskMgr != null)
        {
            if (completionMode == TaskCompletionMode.CompleteCurrentStep)
            {
                taskMgr.CompleteCurrentStep();
            }
            else if (completeStepIndex >= 0 && taskMgr.CurrentStepIndex == completeStepIndex)
            {
                taskMgr.CompleteSpecificStep(completeStepIndex);
            }
        }

        onChallengeCompleted?.Invoke();
    }

    private void TriggerAnimatorSafe(Animator anim, string triggerName)
    {
        if (anim == null || anim.runtimeAnimatorController == null || string.IsNullOrWhiteSpace(triggerName))
            return;

        int hash = Animator.StringToHash(triggerName);
        var parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hash && parameters[i].type == AnimatorControllerParameterType.Trigger)
            {
                anim.SetTrigger(hash);
                return;
            }
        }
    }

    private void UpdateStatusText(string msg)
    {
        if (statusPromptText != null)
            statusPromptText.text = msg;
        else if (!string.IsNullOrEmpty(msg))
            Debug.Log($"[BallCatchingChallenge] {msg}");
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 origin = throwOrigin != null
            ? throwOrigin.position
            : transform.position + Vector3.up * 1.35f + transform.forward * 0.4f;

        Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.9f);
        Gizmos.DrawWireSphere(origin, 0.12f);

        if (distanceMode != ThrowDistanceMode.AutoFromNPCToPlayer)
        {
            Vector3 previewEnd = origin + transform.forward * throwDistance;
            Gizmos.DrawLine(origin, previewEnd);
            Gizmos.DrawWireSphere(previewEnd, 0.15f);
        }
    }
}