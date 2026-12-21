using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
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
    [Tooltip("每顆球之間的準備間隔（秒，建議設 2.0 ~ 2.5 秒讓 NPC 有足夠時間做完接中/失誤反應動畫）")]
    public float intervalBetweenThrows = 2.2f;

    [Header("3. 變速球設定（Variable Speed）")]
    public VariableBallMode variableSpeedMode = VariableBallMode.RandomMix;
    [Range(0f, 1f)]
    public float speedVariationIntensity = 0.75f;
    public AnimationCurve customSpeedCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    public bool showPitchTypeHint = false;

    [Header("4. NPC 動畫反饋連動（丟球 ＋ 接中鼓勵 ＋ 失誤惋惜 ＋ 慶祝）")]
    [Tooltip("NPC 的 Animator（留空會自動抓取此物件或子物件上的 Animator）")]
    public Animator npcAnimator;

    [Tooltip("NPC 丟球動作的 Trigger 參數名稱")]
    public string npcThrowTrigger = "Throw";
    [Tooltip("觸發丟球動畫後，延遲幾秒才真正生成並飛出球體（用來對齊手臂揮出放球的瞬間）")]
    [Range(0f, 2.0f)]
    public float throwReleaseDelay = 0.45f;

    [Space(4)]
    [Tooltip("【反饋 1：單球接中】玩家成功接住單顆球時（尚未集滿全部），NPC 播放的鼓勵動作 Trigger")]
    public string npcSingleCatchTrigger = "SingleCatch";

    [Tooltip("【反饋 2：接球失誤】玩家沒接中球（太早/太晚出手或漏接）時，NPC 播放的惋惜動作 Trigger")]
    public string npcMissCatchTrigger = "Miss";

    [Tooltip("選填：若想區分「太早/太晚按錯時機」與「完全沒按漏接」使用不同動畫可填此欄；留空則統一使用上方的 Miss")]
    public string npcBadTimingTrigger = "";

    [Tooltip("【反饋 3：全部完成慶祝】玩家接滿全部球數完成挑戰時，NPC 播放的慶祝動作 Trigger")]
    public string npcCelebrateTrigger = "Celebrate";

    [Space(4)]
    [Tooltip("丟球挑戰進行期間，讓 NPC 自動面向玩家")]
    public bool npcFacePlayerDuringChallenge = true;
    [Tooltip("若 NPC 模型正面方向相反（背對玩家），可設為 180 修正")]
    public float npcModelYawOffset = 0f;

    [Space(6)]
    [Tooltip("選填：若玩家角色（playerbase 或手部模型）掛有 Animator，可綁定以播放玩家完成慶祝動作")]
    public Animator playerAnimator;
    [Tooltip("玩家角色完成挑戰時播放的慶祝動作 Trigger 參數名稱")]
    public string playerCelebrateTrigger = "Celebrate";

    [Header("5. 球體外觀、準星互動提示與生成點")]
    [Tooltip("NPC 拋球的起點（建議綁定在 NPC 右手骨架 Hand_R 下，留空則使用物件上方 1.35m 處）")]
    public Transform throwOrigin;
    [Tooltip("球的 Prefab（留空時程式會自動生成一顆亮橘色測試球）")]
    public GameObject ballPrefab;
    [Tooltip("球的物理直徑（公尺），預設 0.22m")]
    public float ballDiameter = 0.22f;
    public bool addMotionTrail = true;
    public bool randomizeBallScale = false;

    [Space(4)]
    [Tooltip("準心對準飛過來的球時，互動提示框顯示的動作名稱")]
    public string ballInteractPrompt = "接球";
    [Tooltip("勾選後，只有當球飛進可接距離窗口（0.45m ~ 1.65m）時才亮起互動提示；取消勾選則進入視野內即亮起（考驗自行抓時機）")]
    public bool onlyInteractableInCatchWindow = false;
    [Tooltip("球體互動碰撞器放大倍率（增加瞄準飛行中球體的容錯率）")]
    [Range(1.0f, 2.5f)]
    public float ballColliderScaleMultiplier = 1.35f;

    [Header("6. 接球距離窗口與防連點冷卻")]
    public float maxCatchDistance = 1.65f;
    public float minCatchDistance = 0.45f;
    public float missCooldown = 0.65f;

    [Header("7. 提示文字與音效（選填）")]
    public TextMeshProUGUI statusPromptText;
    public AudioSource audioSource;
    public AudioClip throwClip;
    public AudioClip catchSuccessClip;
    public AudioClip catchFailClip;

    [Header("8. 完成挑戰後的對話與自訂事件")]
    public List<DialogueLine> onCompleteDialogue = new List<DialogueLine>();
    public UnityEvent onChallengeCompleted;

    private Camera playerCam;
    private ThrownBall activeBall;
    private InteractableObject activeBallInteractable;
    private Coroutine challengeLoopCoroutine;
    public bool IsRunning => isChallengeRunning;
    internal AkinetopsiaMode motionPractice;
    internal RiddochTaskController riddochPractice;
    internal InteractableObject CatchTarget => activeBallInteractable && activeBallInteractable.isInteractable
        ? activeBallInteractable : null;
    private bool isChallengeRunning = false;
    private int currentCatches = 0;
    private float nextAllowedCatchTime = 0f;
    private int lastCatchAttemptFrame = -1;
    private bool hasTriggeredMissAnimForCurrentBall = false;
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

        if (playerAnimator == null)
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
            if (pm != null)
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
        lastCatchAttemptFrame = -1;
        hasTriggeredMissAnimForCurrentBall = false;

        UpdateStatusText($"準備接球！注意球速可能隨時變化（進度：0 / {requiredCatches}）");

        if (challengeLoopCoroutine != null) StopCoroutine(challengeLoopCoroutine);
        challengeLoopCoroutine = StartCoroutine(ThrowLoop());
    }

    public void StopChallenge()
    {
        isChallengeRunning = false;
        if (challengeLoopCoroutine != null) StopCoroutine(challengeLoopCoroutine);
        CleanupActiveBall();
        ResetAllNpcFeedbackTriggers();
        UpdateStatusText(string.Empty);
    }

    void Update()
    {
        if (!isChallengeRunning || Time.timeScale == 0f) return;
        if (DialogueManager.IsDialogueOpen) return;

        // 若勾選「僅在最佳接球距離窗口內亮起互動提示」，動態更新球的 isInteractable 狀態
        if (onlyInteractableInCatchWindow && activeBall != null && activeBallInteractable != null)
        {
            float dist = activeBall.CurrentDistanceToPlayer;
            bool inWindow = activeBall.IsFlying && dist <= maxCatchDistance && dist >= minCatchDistance;
            activeBallInteractable.SetInteractable(inWindow);
        }

        if (WasCatchInputPressedThisFrame())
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

    private bool WasCatchInputPressedThisFrame()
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

        bool isVR = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = !isVR && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);
        if (isTouch && Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;
            if (touch.press.wasPressedThisFrame && touch.position.ReadValue().x >= Screen.width * 0.45f)
            {
                int id = touch.touchId.ReadValue();
                if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject(id))
                    return true;
            }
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

            hasTriggeredMissAnimForCurrentBall = false;

            ResetAllNpcFeedbackTriggers();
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

        var perception = CannabisPerceptionController.Active;
        BallSpeedProfile chosenProfile = perception
            ? (currentCatches == 1 ? BallSpeedProfile.MidAirHesitation : BallSpeedProfile.Constant)
            : PickBallSpeedProfile();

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

        // 註冊為標準 InteractableObject，讓 GazeInteractor 準星瞄準時亮起提示導引與按鍵圖示
        SetupBallAsInteractable(ballObj);

        if (motionPractice)
        {
            motionPractice.TrackBall(ballObj);
            foreach (var trail in ballObj.GetComponentsInChildren<TrailRenderer>(true)) trail.enabled = false;
        }
        else if (!riddochPractice && addMotionTrail && ballObj.GetComponent<TrailRenderer>() == null)
        {
            AttachMotionTrail(ballObj, finalDiameter);
        }

        activeBall = ballObj.GetComponent<ThrownBall>();
        if (activeBall == null)
            activeBall = ballObj.AddComponent<ThrownBall>();

        PlaySound(throwClip);

        string pitchTag = showPitchTypeHint ? $"【{GetProfileDisplayName(chosenProfile)}】" : string.Empty;
        UpdateStatusText($"{pitchTag}球飛過來了！看準距離接球（進度：{currentCatches} / {requiredCatches}）");

        activeBall.Launch(
            actualOrigin,
            actualDestination,
            computedDuration,
            throwArcHeight,
            playerCam.transform,
            chosenProfile,
            perception ? perception.PitchSlowdown : speedVariationIntensity,
            customSpeedCurve,
            onMissed: HandleBallMissed
        );
    }

    private void SetupBallAsInteractable(GameObject ballObj)
    {
        if (ballObj == null) return;

        // 1. 設為 Interactable 圖層，確保 GazeInteractor 的 SphereCast 能偵測到
        int interactableLayer = LayerMask.NameToLayer("Interactable");
        if (interactableLayer != -1)
        {
            SetLayerRecursively(ballObj, interactableLayer);
        }

        // 2. 確保至少有一個非 Trigger 實體碰撞器，並微幅放大半徑提升飛行瞄準容錯
        SphereCollider sphereCol = ballObj.GetComponent<SphereCollider>();
        if (sphereCol == null)
        {
            Collider[] existingCols = ballObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < existingCols.Length; i++)
            {
                if (existingCols[i] != null)
                    Destroy(existingCols[i]);
            }
            sphereCol = ballObj.AddComponent<SphereCollider>();
        }
        sphereCol.isTrigger = false;
        sphereCol.radius = 0.5f * ballColliderScaleMultiplier;

        // 3. 忽略球體與玩家 CharacterController / 碰撞器的物理碰撞，避免球飛近時撞開玩家
        IgnorePlayerCollisions(sphereCol);

        // 4. 掛載並設定 InteractableObject，讓準星旁顯示「接球」提示導引並支援觸屏點擊
        InteractableObject interactable = ballObj.GetComponent<InteractableObject>();
        if (interactable == null)
            interactable = ballObj.AddComponent<InteractableObject>();

        interactable.isInteractable = !onlyInteractableInCatchWindow;
        interactable.defaultPrompt = string.IsNullOrWhiteSpace(ballInteractPrompt) ? "接球" : ballInteractPrompt;

        if (interactable.onInteract == null)
            interactable.onInteract = new UnityEvent();

        interactable.onInteract.RemoveListener(TryCatchActiveBall);
        interactable.onInteract.AddListener(TryCatchActiveBall);

        activeBallInteractable = interactable;
    }

    private void IgnorePlayerCollisions(Collider ballCollider)
    {
        if (ballCollider == null) return;

        PlayerMovement pm = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        if (pm != null)
        {
            Collider[] playerCols = pm.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < playerCols.Length; i++)
            {
                if (playerCols[i] != null && playerCols[i] != ballCollider)
                {
                    Physics.IgnoreCollision(ballCollider, playerCols[i], true);
                }
            }
        }
        else if (playerCam != null && playerCam.transform.root != null)
        {
            Collider[] rootCols = playerCam.transform.root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < rootCols.Length; i++)
            {
                if (rootCols[i] != null && rootCols[i] != ballCollider)
                {
                    Physics.IgnoreCollision(ballCollider, rootCols[i], true);
                }
            }
        }
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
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
            Destroy(activeBall.gameObject);
            activeBall = null;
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

    public void TryCatchActiveBall()
    {
        if (activeBall == null || !activeBall.IsFlying) return;

        // 同幀防重複觸發鎖定（避免 GazeInteractor 互動鈕與鍵盤/手把在同一幀重複結算兩次）
        if (lastCatchAttemptFrame == Time.frameCount)
            return;
        lastCatchAttemptFrame = Time.frameCount;

        if (Time.unscaledTime < nextAllowedCatchTime)
            return;

        float dist = activeBall.CurrentDistanceToPlayer;
        string pitchName = GetProfileDisplayName(activeBall.ActiveProfile);

        if (dist <= maxCatchDistance && dist >= minCatchDistance)
        {
            activeBall.MarkAsCaught();
            CleanupActiveBall();

            currentCatches++;
            if (motionPractice) motionPractice.ShowScore(currentCatches);
            if (riddochPractice) riddochPractice.ShowScore(currentCatches);
            PlaySound(catchSuccessClip);

            if (currentCatches < requiredCatches)
            {
                TriggerNpcCatchFeedbackAnim();
            }

            UpdateStatusText($"✔ 漂亮接住{pitchName}！（距離 {dist:F2}m｜進度：{currentCatches} / {requiredCatches}）");
        }
        else if (dist > maxCatchDistance)
        {
            nextAllowedCatchTime = Time.unscaledTime + missCooldown;
            PlaySound(catchFailClip);
            TriggerNpcMissFeedbackAnim(isBadTimingInput: true);
            UpdateStatusText($"✖ 太早出手了！球還在 {dist:F1} 公尺外，等靠近一點再接");
        }
        else
        {
            nextAllowedCatchTime = Time.unscaledTime + missCooldown;
            PlaySound(catchFailClip);
            TriggerNpcMissFeedbackAnim(isBadTimingInput: true);
            UpdateStatusText("✖ 太慢了！球已經飛過身邊");
        }
    }

    private void HandleBallMissed(ThrownBall ball)
    {
        string pitchName = ball != null ? GetProfileDisplayName(ball.ActiveProfile) : "球";
        if (activeBallInteractable != null)
        {
            activeBallInteractable.SetInteractable(false);
            activeBallInteractable = null;
        }
        if (ball != null)
            Destroy(ball.gameObject);
        activeBall = null;

        if (isChallengeRunning && currentCatches < requiredCatches)
        {
            PlaySound(catchFailClip);
            TriggerNpcMissFeedbackAnim(isBadTimingInput: false);
            UpdateStatusText($"錯過這顆{pitchName}了！準備下一球（進度：{currentCatches} / {requiredCatches}）");
        }
    }

    private void TriggerNpcCatchFeedbackAnim()
    {
        ResetTriggerSafe(npcAnimator, npcMissCatchTrigger);
        ResetTriggerSafe(npcAnimator, npcBadTimingTrigger);
        TriggerAnimatorSafe(npcAnimator, npcSingleCatchTrigger);
    }

    private void TriggerNpcMissFeedbackAnim(bool isBadTimingInput)
    {
        if (hasTriggeredMissAnimForCurrentBall) return;
        hasTriggeredMissAnimForCurrentBall = true;

        ResetTriggerSafe(npcAnimator, npcSingleCatchTrigger);

        string triggerToUse = (isBadTimingInput && !string.IsNullOrWhiteSpace(npcBadTimingTrigger))
            ? npcBadTimingTrigger
            : npcMissCatchTrigger;

        TriggerAnimatorSafe(npcAnimator, triggerToUse);
    }

    private void ResetAllNpcFeedbackTriggers()
    {
        ResetTriggerSafe(npcAnimator, npcSingleCatchTrigger);
        ResetTriggerSafe(npcAnimator, npcMissCatchTrigger);
        ResetTriggerSafe(npcAnimator, npcBadTimingTrigger);
        ResetTriggerSafe(npcAnimator, npcCelebrateTrigger);
    }

    private void CompleteChallenge()
    {
        isChallengeRunning = false;
        UpdateStatusText(motionPractice || riddochPractice ? string.Empty : "✔ 深度知覺變速接球挑戰完成！");

        ResetTriggerSafe(npcAnimator, npcSingleCatchTrigger);
        ResetTriggerSafe(npcAnimator, npcMissCatchTrigger);
        ResetTriggerSafe(npcAnimator, npcBadTimingTrigger);

        TriggerAnimatorSafe(npcAnimator, npcCelebrateTrigger);
        TriggerAnimatorSafe(playerAnimator, playerCelebrateTrigger);

        if (riddochPractice)
        {
            riddochPractice.Finish();
            return;
        }
        if (motionPractice)
        {
            motionPractice.Finish(() => onChallengeCompleted?.Invoke());
            return;
        }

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

    private void ResetTriggerSafe(Animator anim, string triggerName)
    {
        if (anim == null || anim.runtimeAnimatorController == null || string.IsNullOrWhiteSpace(triggerName))
            return;

        int hash = Animator.StringToHash(triggerName);
        var parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hash && parameters[i].type == AnimatorControllerParameterType.Trigger)
            {
                anim.ResetTrigger(hash);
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
        {
            var perception = CannabisPerceptionController.Active;
            audioSource.PlayOneShot(clip, perception ? perception.BallLevel : 1f);
        }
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
