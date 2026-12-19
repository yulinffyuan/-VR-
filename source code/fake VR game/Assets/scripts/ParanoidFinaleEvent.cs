using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

public class ParanoidFinaleEvent : MonoBehaviour
{
    [Header("1. 模式限制與觸發設定")]
    [Tooltip("勾選後，僅在被害妄想模式（SelectedDefect == 9）下才會觸發")]
    public bool onlyInParanoidMode = true;
    [Tooltip("勾選後，整場遊戲只會觸發一次")]
    public bool triggerOnce = true;

    [Header("2. 關聯 `dark_figure` 黑影角色（現身盯視 ＋ 對話後追擊）")]
    [Tooltip("請將 Hierarchy 中的 `dark_figure` 拖曳到此欄位（留空會自動依名稱尋找 dark_figure）")]
    public DarkFigurePursuer darkFigurePursuer;
    [Tooltip("瞄準 `dark_figure` 座標的高度偏移（預設 1.35 公尺對準黑影頭部/胸口）")]
    public float darkFigureLookHeightOffset = 1.35f;

    [Header("3. 視角強制轉向設定")]
    [Tooltip("請拖入 `playerbase`（留空會自動尋找 CharacterController）")]
    public Transform playerRoot;
    [Tooltip("請拖入 `CameraPivot`（留空會自動尋找 playerbase 底下的 CameraPivot）")]
    public Transform cameraPivot;
    [Tooltip("請拖入 `Main Camera`（留空會自動使用 Camera.main）")]
    public Transform mainCameraTransform;
    [Tooltip("視角轉向黑影座標所需的時間（秒）")]
    [Range(0.2f, 3.0f)]
    public float cameraTurnDuration = 0.85f;
    [Tooltip("對話期間是否鎖定玩家移動與視角對準黑影（對話結束黑影追擊時會自動解鎖）")]
    public bool lockPlayerControlDuringDialogue = true;

    [Header("4. 高潮對話序列（隨對話進行，眼睛貼圖與重疊幻聽會逐步加劇）")]
    public List<DialogueLine> finaleDialogueLines = new List<DialogueLine>
    {
        new DialogueLine { speakerName = "內心獨白", content = "……不對。太安靜了。" },
        new DialogueLine { speakerName = "內心獨白", content = "門口那個人影……它從剛才就一直站在那裡！" },
        new DialogueLine { speakerName = "內心獨白", content = "所有人都在看我……每一雙眼睛都在盯著我的一舉一動！" },
        new DialogueLine { speakerName = "內心獨白", content = "它朝我走過來了——快逃！！" }
    };

    [Header("5. 主角周圍浮現的「盯視眼睛貼圖」設定")]
    [Tooltip("拖入一張或多張眼睛貼圖（Sprite，建議背景透明的 PNG）")]
    public Sprite[] eyeSprites;
    [Range(4, 36)]
    public int maxEyeCount = 18;
    public Vector2 eyeSpawnRadiusRange = new Vector2(1.4f, 3.2f);
    public Vector2 eyeHeightOffsetRange = new Vector2(-0.35f, 0.95f);
    public float eyeScale = 0.32f;

    [Header("6. 全場 NPC 轉向與全域盯視動畫設定（自動排除 dark_figure 並關閉其餘 NPC 的 NavMeshAgent）")]
    public bool includeAllSceneNPCs = true;
    public List<Transform> extraWatcherTransforms = new List<Transform>();
    public float npcTurnSpeed = 4.5f;

    [Space(6)]
    public string globalNpcStareTrigger = "Stare";
    public string globalNpcStareBool = "IsStaring";
    public UnityEvent onTriggerGlobalNpcStareAnimation;

    [Header("7. 幻聽重疊爆發設定")]
    public bool enableOverlappingWhispers = true;
    [Range(0f, 1f)]
    public float overlapWhisperVolume = 0.85f;

    [Header("8. 對話結束、黑影開始追擊時觸發的額外事件（選填）")]
    public UnityEvent onChaseStarted;

    private bool hasTriggered = false;
    private bool isEventRunning = false;
    private bool isHoldingDialogueCameraLock = false;
    private Transform resolvedDarkFigureTransform;
    private float currentEscalationProgress = 0f;

    private readonly List<EyeVisualInstance> spawnedEyes = new List<EyeVisualInstance>();
    private readonly List<Transform> allWatchers = new List<Transform>();
    private readonly List<Animator> watcherAnimators = new List<Animator>();
    private readonly List<NavMeshAgent> disabledNpcNavAgents = new List<NavMeshAgent>();
    private readonly List<MonoBehaviour> disabledPlayerScripts = new List<MonoBehaviour>();

    private AudioSource[] overlapAudioSources;
    private Coroutine overlapWhisperRoutine;

    private class EyeVisualInstance
    {
        public GameObject obj;
        public SpriteRenderer renderer;
        public Vector3 localOffsetFromPlayer;
        public float appearThreshold;
        public float baseScale;
        public float phaseOffset;
    }

    void Awake()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) == VisualEffectManager.GroupDefectId)
        {
            enabled = false;
            return;
        }
        ResolvePlayerAndCameraTransforms();
        ResolveDarkFigureReference();
        SetupOverlapAudioChannels();
    }

    private void ResolvePlayerAndCameraTransforms()
    {
        if (playerRoot == null)
        {
            GameObject pb = GameObject.Find("playerbase");
            if (pb != null) playerRoot = pb.transform;
        }

        if (playerRoot == null)
        {
            CharacterController cc = FindAnyObjectByType<CharacterController>();
            if (cc != null) playerRoot = cc.transform;
        }

        if (cameraPivot == null && playerRoot != null)
        {
            Transform pivot = playerRoot.Find("CameraPivot");
            if (pivot != null) cameraPivot = pivot;
        }

        if (mainCameraTransform == null && Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }
    }

    private void ResolveDarkFigureReference()
    {
        if (darkFigurePursuer == null)
        {
            darkFigurePursuer = FindAnyObjectByType<DarkFigurePursuer>(FindObjectsInactive.Include);
        }

        if (darkFigurePursuer != null)
        {
            resolvedDarkFigureTransform = darkFigurePursuer.transform;
            return;
        }

        GameObject dfObj = GameObject.Find("dark_figure");
        if (dfObj != null)
        {
            resolvedDarkFigureTransform = dfObj.transform;
            darkFigurePursuer = dfObj.GetComponent<DarkFigurePursuer>();
        }
    }

    private Vector3 GetDarkFigureTargetWorldPosition()
    {
        if (resolvedDarkFigureTransform == null)
            ResolveDarkFigureReference();

        if (resolvedDarkFigureTransform != null)
        {
            return resolvedDarkFigureTransform.position + Vector3.up * darkFigureLookHeightOffset;
        }

        return Vector3.zero;
    }

    private void SetupOverlapAudioChannels()
    {
        overlapAudioSources = new AudioSource[2];
        for (int i = 0; i < overlapAudioSources.Length; i++)
        {
            GameObject ch = new GameObject($"ParanoidOverlapWhisper_{i}");
            ch.transform.SetParent(transform, false);
            AudioSource src = ch.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.panStereo = (i == 0) ? -0.9f : 0.9f;
            overlapAudioSources[i] = src;
        }
    }

    public void TriggerParanoidFinale()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) == VisualEffectManager.GroupDefectId) return;
        if (triggerOnce && hasTriggered) return;

        if (onlyInParanoidMode)
        {
            bool isParanoid = VisualEffectManager.IsParanoidGlobalActive ||
                              PlayerPrefs.GetInt("SelectedDefect", 0) == 9;
            if (!isParanoid) return;
        }

        hasTriggered = true;
        StartCoroutine(RunFinaleSequenceRoutine());
    }

    private IEnumerator RunFinaleSequenceRoutine()
    {
        isEventRunning = true;
        currentEscalationProgress = 0.05f;

        ResolvePlayerAndCameraTransforms();
        ResolveDarkFigureReference();

        // 1. 喚醒隱藏中的 dark_figure 現身並盯視主角
        if (darkFigurePursuer != null)
        {
            darkFigurePursuer.AppearAndStare();
        }
        else if (resolvedDarkFigureTransform != null)
        {
            resolvedDarkFigureTransform.gameObject.SetActive(true);
        }

        // 2. 收集場地中所有 NPC（排除 dark_figure），暫時關閉其 NavMeshAgent 防止平移，並執行全域盯視動畫
        CollectAllWatchersAndFreezeNavAgents();
        TriggerGlobalNpcStareAnimations();

        // 3. 對話期間暫時鎖定玩家移動與 MagicWindowCamera 轉頭
        if (lockPlayerControlDuringDialogue)
            SetPlayerControlLocked(true);

        // 4. 喚醒嚴重幻聽與強烈四周黑邊暗角
        if (PerceptualAudioManager.Instance != null)
        {
            PerceptualAudioManager.Instance.SetParanoidSevereState();
        }

        // 5. 生成周圍盯視眼睛貼圖
        SpawnSurroundingEyes();

        // 6. 依據 Main Camera 實際朝向，旋轉 playerbase 讓黑影出現在視線正中央
        if (resolvedDarkFigureTransform != null)
        {
            yield return StartCoroutine(ForceLookAtDarkFigureRoutine(cameraTurnDuration));
            if (lockPlayerControlDuringDialogue)
                isHoldingDialogueCameraLock = true;
        }

        // 7. 啟動重疊幻聽協程
        if (enableOverlappingWhispers)
        {
            overlapWhisperRoutine = StartCoroutine(OverlappingWhisperLoop());
        }

        // 8. 播放高潮對話序列
        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        int totalLines = (finaleDialogueLines != null) ? finaleDialogueLines.Count : 0;
        int currentLineIndex = 0;

        if (dlgMgr != null && totalLines > 0)
        {
            bool dialogueCompleted = false;

            dlgMgr.StartDialogue(
                finaleDialogueLines,
                onComplete: () =>
                {
                    dialogueCompleted = true;
                },
                onLineStarted: (line) =>
                {
                    currentLineIndex++;
                    currentEscalationProgress = Mathf.Clamp01((float)currentLineIndex / Mathf.Max(1, totalLines));
                }
            );

            while (!dialogueCompleted)
            {
                yield return null;
            }
        }
        else
        {
            float t = 0f;
            while (t < 3.5f)
            {
                t += Time.deltaTime;
                currentEscalationProgress = Mathf.Clamp01(t / 3.5f);
                yield return null;
            }
        }

        // 9. 對話結束：解除視角鎖定與移動限制，並命令 dark_figure 開始追擊玩家
        isHoldingDialogueCameraLock = false;
        currentEscalationProgress = 1f;
        if (lockPlayerControlDuringDialogue)
            SetPlayerControlLocked(false);

        if (darkFigurePursuer != null)
        {
            darkFigurePursuer.StartChasingPlayer();
        }

        onChaseStarted?.Invoke();
    }

    void Update()
    {
        if (!isEventRunning) return;

        UpdateAllWatchersStare();
        UpdateSurroundingEyesVisual();
    }

    void LateUpdate()
    {
        if (isEventRunning && isHoldingDialogueCameraLock && resolvedDarkFigureTransform != null)
        {
            AlignPlayerRootToCameraGaze(GetDarkFigureTargetWorldPosition(), 1f);
        }
    }

    private bool IsDarkFigureTransform(Transform target)
    {
        if (target == null) return true;
        if (resolvedDarkFigureTransform != null &&
            (target == resolvedDarkFigureTransform || target.IsChildOf(resolvedDarkFigureTransform)))
            return true;

        if (target.GetComponentInParent<DarkFigurePursuer>() != null)
            return true;

        string lowerName = target.name.ToLowerInvariant();
        if (lowerName.Contains("dark_figure") || lowerName.Contains("darkfigure"))
            return true;

        return false;
    }

    private void RegisterWatcher(Transform watcher)
    {
        if (IsDarkFigureTransform(watcher)) return;

        if (!allWatchers.Contains(watcher))
        {
            allWatchers.Add(watcher);

            NPCBehaviorController npcCtrl = watcher.GetComponent<NPCBehaviorController>();
            if (npcCtrl != null)
                npcCtrl.StopTalking();

            NavMeshAgent[] agents = watcher.GetComponentsInChildren<NavMeshAgent>(true);
            for (int i = 0; i < agents.Length; i++)
            {
                NavMeshAgent agent = agents[i];
                if (agent != null && agent.enabled)
                {
                    if (agent.isOnNavMesh)
                    {
                        agent.isStopped = true;
                        agent.ResetPath();
                    }
                    agent.velocity = Vector3.zero;
                    agent.enabled = false;
                    if (!disabledNpcNavAgents.Contains(agent))
                        disabledNpcNavAgents.Add(agent);
                }
            }

            Animator anim = watcher.GetComponentInChildren<Animator>(true);
            if (anim != null && !watcherAnimators.Contains(anim))
                watcherAnimators.Add(anim);
        }
    }

    private void CollectAllWatchersAndFreezeNavAgents()
    {
        allWatchers.Clear();
        watcherAnimators.Clear();
        disabledNpcNavAgents.Clear();

        if (includeAllSceneNPCs)
        {
            NPCBehaviorController[] npcs = FindObjectsByType<NPCBehaviorController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                if (npcs[i] != null)
                    RegisterWatcher(npcs[i].transform);
            }

            NavMeshAgent[] allAgents = FindObjectsByType<NavMeshAgent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < allAgents.Length; i++)
            {
                if (allAgents[i] == null) continue;
                Transform agentRoot = allAgents[i].transform;
                if (playerRoot != null && (agentRoot == playerRoot || agentRoot.IsChildOf(playerRoot))) continue;
                if (IsDarkFigureTransform(agentRoot)) continue;

                RegisterWatcher(agentRoot);
            }
        }

        if (extraWatcherTransforms != null)
        {
            for (int i = 0; i < extraWatcherTransforms.Count; i++)
            {
                if (extraWatcherTransforms[i] != null)
                    RegisterWatcher(extraWatcherTransforms[i]);
            }
        }
    }

    private void RestoreDisabledNpcNavAgents()
    {
        for (int i = 0; i < disabledNpcNavAgents.Count; i++)
        {
            if (disabledNpcNavAgents[i] != null)
                disabledNpcNavAgents[i].enabled = true;
        }
        disabledNpcNavAgents.Clear();
    }

    public void TriggerGlobalNpcStareAnimations()
    {
        for (int i = 0; i < watcherAnimators.Count; i++)
        {
            Animator anim = watcherAnimators[i];
            if (anim == null || anim.runtimeAnimatorController == null) continue;

            for (int p = 0; p < anim.parameters.Length; p++)
            {
                AnimatorControllerParameter param = anim.parameters[p];
                if (!string.IsNullOrEmpty(globalNpcStareTrigger) &&
                    param.name == globalNpcStareTrigger &&
                    param.type == AnimatorControllerParameterType.Trigger)
                {
                    anim.ResetTrigger(globalNpcStareTrigger);
                    anim.SetTrigger(globalNpcStareTrigger);
                }
                else if (!string.IsNullOrEmpty(globalNpcStareBool) &&
                         param.name == globalNpcStareBool &&
                         param.type == AnimatorControllerParameterType.Bool)
                {
                    anim.SetBool(globalNpcStareBool, true);
                }
            }
        }

        onTriggerGlobalNpcStareAnimation?.Invoke();
    }

    private void ResetGlobalNpcStareAnimations()
    {
        if (string.IsNullOrEmpty(globalNpcStareBool)) return;

        for (int i = 0; i < watcherAnimators.Count; i++)
        {
            Animator anim = watcherAnimators[i];
            if (anim == null || anim.runtimeAnimatorController == null) continue;

            for (int p = 0; p < anim.parameters.Length; p++)
            {
                AnimatorControllerParameter param = anim.parameters[p];
                if (param.name == globalNpcStareBool && param.type == AnimatorControllerParameterType.Bool)
                {
                    anim.SetBool(globalNpcStareBool, false);
                }
            }
        }
    }

    private void UpdateAllWatchersStare()
    {
        Transform targetTransform = (mainCameraTransform != null) ? mainCameraTransform : playerRoot;
        if (targetTransform == null) return;

        Vector3 playerPos = targetTransform.position;

        for (int i = 0; i < allWatchers.Count; i++)
        {
            Transform npc = allWatchers[i];
            if (npc == null) continue;

            Vector3 flatDir = playerPos - npc.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                npc.rotation = Quaternion.Slerp(npc.rotation, targetRot, npcTurnSpeed * Time.deltaTime);
            }
        }
    }

    private void SpawnSurroundingEyes()
    {
        ClearSpawnedEyes();

        if (eyeSprites == null || eyeSprites.Length == 0) return;
        Transform center = (mainCameraTransform != null) ? mainCameraTransform : playerRoot;
        if (center == null) return;

        for (int i = 0; i < maxEyeCount; i++)
        {
            Sprite chosenSprite = eyeSprites[i % eyeSprites.Length];
            if (chosenSprite == null) continue;

            float t = (float)i / Mathf.Max(1, maxEyeCount);
            float angleDeg = (i * 137.5f) % 360f;
            float angleRad = angleDeg * Mathf.Deg2Rad;
            float radius = Mathf.Lerp(eyeSpawnRadiusRange.x, eyeSpawnRadiusRange.y, (i % 3) / 2f);
            float heightOffset = Mathf.Lerp(eyeHeightOffsetRange.x, eyeHeightOffsetRange.y, Mathf.Sin(i * 1.7f) * 0.5f + 0.5f);

            Vector3 offset = new Vector3(
                Mathf.Cos(angleRad) * radius,
                heightOffset,
                Mathf.Sin(angleRad) * radius
            );

            GameObject eyeObj = new GameObject($"ParanoidStaringEye_{i}");
            eyeObj.transform.position = center.position + offset;

            SpriteRenderer sr = eyeObj.AddComponent<SpriteRenderer>();
            sr.sprite = chosenSprite;
            sr.sortingOrder = 50;
            Color c = sr.color;
            c.a = 0f;
            sr.color = c;

            float scaleJitter = eyeScale * Random.Range(0.8f, 1.25f);
            eyeObj.transform.localScale = Vector3.one * scaleJitter;

            spawnedEyes.Add(new EyeVisualInstance
            {
                obj = eyeObj,
                renderer = sr,
                localOffsetFromPlayer = offset,
                appearThreshold = t * 0.85f,
                baseScale = scaleJitter,
                phaseOffset = Random.Range(0f, Mathf.PI * 2f)
            });
        }
    }

    private void UpdateSurroundingEyesVisual()
    {
        Transform cam = (mainCameraTransform != null) ? mainCameraTransform : playerRoot;
        if (cam == null) return;

        for (int i = 0; i < spawnedEyes.Count; i++)
        {
            EyeVisualInstance eye = spawnedEyes[i];
            if (eye == null || eye.obj == null || eye.renderer == null) continue;

            Vector3 floatDrift = new Vector3(
                Mathf.Sin(Time.time * 1.4f + eye.phaseOffset) * 0.06f,
                Mathf.Cos(Time.time * 1.8f + eye.phaseOffset) * 0.05f,
                0f
            );
            eye.obj.transform.position = cam.position + eye.localOffsetFromPlayer + floatDrift;
            eye.obj.transform.rotation = Quaternion.LookRotation(eye.obj.transform.position - cam.position, Vector3.up);

            float localProgress = Mathf.InverseLerp(eye.appearThreshold, eye.appearThreshold + 0.22f, currentEscalationProgress);
            float targetAlpha = localProgress * 0.92f;

            Color col = eye.renderer.color;
            col.a = Mathf.MoveTowards(col.a, targetAlpha, 1.5f * Time.deltaTime);
            eye.renderer.color = col;

            float scalePulse = 1f + Mathf.Sin(Time.time * 2.6f + eye.phaseOffset) * 0.08f;
            eye.obj.transform.localScale = Vector3.one * (eye.baseScale * scalePulse);
        }
    }

    private IEnumerator OverlappingWhisperLoop()
    {
        yield return new WaitForSeconds(0.5f);

        while (isEventRunning)
        {
            PerceptualAudioManager audioMgr = PerceptualAudioManager.Instance;
            if (audioMgr != null && audioMgr.paranoidWhisperClips != null && audioMgr.paranoidWhisperClips.Length > 0)
            {
                float interval = Mathf.Lerp(2.2f, 0.65f, currentEscalationProgress);
                int activeChannelCount = (currentEscalationProgress >= 0.45f) ? 2 : 1;

                for (int ch = 0; ch < activeChannelCount; ch++)
                {
                    AudioSource src = overlapAudioSources[ch];
                    if (src != null && !src.isPlaying)
                    {
                        AudioClip clip = audioMgr.paranoidWhisperClips[Random.Range(0, audioMgr.paranoidWhisperClips.Length)];
                        if (clip != null)
                        {
                            src.clip = clip;
                            src.pitch = Random.Range(0.76f, 0.92f);
                            src.volume = overlapWhisperVolume * Mathf.Lerp(0.55f, 1.0f, currentEscalationProgress);
                            src.panStereo = (ch == 0) ? Random.Range(-0.95f, -0.4f) : Random.Range(0.4f, 0.95f);
                            src.Play();
                        }
                    }
                }

                yield return new WaitForSeconds(interval);
            }
            else
            {
                yield return new WaitForSeconds(1.0f);
            }
        }
    }

    private IEnumerator ForceLookAtDarkFigureRoutine(float duration)
    {
        if (resolvedDarkFigureTransform == null || playerRoot == null) yield break;

        float elapsed = 0f;
        float safeDur = Mathf.Max(0.05f, duration);
        while (elapsed < safeDur && resolvedDarkFigureTransform != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDur));
            AlignPlayerRootToCameraGaze(GetDarkFigureTargetWorldPosition(), t);
            yield return null;
        }

        if (resolvedDarkFigureTransform != null)
            AlignPlayerRootToCameraGaze(GetDarkFigureTargetWorldPosition(), 1f);
    }

    /// <summary>
    /// 計算「Main Camera 當前真實朝向」與「相機指向 dark_figure 方向」的水平夾角差，
    /// 直接旋轉最外層 playerbase 補償該角度差（同時相容平面模式與 VR 頭顯追蹤，不會被子物件角度抵銷）
    /// </summary>
    private void AlignPlayerRootToCameraGaze(Vector3 targetWorldPos, float blend)
    {
        if (playerRoot == null) return;

        Transform cam = (mainCameraTransform != null) ? mainCameraTransform : (cameraPivot != null ? cameraPivot : playerRoot);
        Vector3 camPos = cam.position;

        // 1. 水平方向對齊：計算「相機目前看的方向」到「相機看黑影方向」的 Y 軸角度差
        Vector3 currentFlatForward = cam.forward;
        currentFlatForward.y = 0f;

        Vector3 desiredFlatForward = targetWorldPos - camPos;
        desiredFlatForward.y = 0f;

        if (currentFlatForward.sqrMagnitude > 0.0001f && desiredFlatForward.sqrMagnitude > 0.0001f)
        {
            float signedYawDelta = Vector3.SignedAngle(currentFlatForward.normalized, desiredFlatForward.normalized, Vector3.up);
            Quaternion targetRootRot = Quaternion.Euler(0f, signedYawDelta, 0f) * playerRoot.rotation;
            playerRoot.rotation = Quaternion.Slerp(playerRoot.rotation, targetRootRot, blend);
        }

        // 2. 若非 VR 頭顯模式，同步將 CameraPivot 垂直俯仰角平滑對準黑影高度
        bool isVRMode = PlayerPrefs.GetInt("VRMode", 0) == 1;
        if (!isVRMode && cameraPivot != null)
        {
            Vector3 toTarget = targetWorldPos - cam.position;
            float horizontalDist = new Vector2(toTarget.x, toTarget.z).magnitude;
            if (horizontalDist > 0.001f)
            {
                float targetPitch = Mathf.Clamp(-Mathf.Atan2(toTarget.y, horizontalDist) * Mathf.Rad2Deg, -70f, 70f);
                Vector3 pivotEuler = cameraPivot.localEulerAngles;
                Quaternion desiredPivotRot = Quaternion.Euler(targetPitch, pivotEuler.y, 0f);
                cameraPivot.localRotation = Quaternion.Slerp(cameraPivot.localRotation, desiredPivotRot, blend);
            }
        }
    }

    private void SetPlayerControlLocked(bool locked)
    {
        if (playerRoot == null) return;

        if (locked)
        {
            disabledPlayerScripts.Clear();
            MonoBehaviour[] scripts = playerRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < scripts.Length; i++)
            {
                MonoBehaviour mb = scripts[i];
                if (mb == null || !mb.enabled) continue;
                string typeName = mb.GetType().Name;
                if (typeName.Contains("Movement") ||
                    typeName.Contains("Look") ||
                    typeName.Contains("Controller") ||
                    typeName.Contains("MagicWindow"))
                {
                    mb.enabled = false;
                    disabledPlayerScripts.Add(mb);
                }
            }
        }
        else
        {
            for (int i = 0; i < disabledPlayerScripts.Count; i++)
            {
                if (disabledPlayerScripts[i] != null)
                    disabledPlayerScripts[i].enabled = true;
            }
            disabledPlayerScripts.Clear();
        }
    }

    private void ClearSpawnedEyes()
    {
        for (int i = 0; i < spawnedEyes.Count; i++)
        {
            if (spawnedEyes[i] != null && spawnedEyes[i].obj != null)
                Destroy(spawnedEyes[i].obj);
        }
        spawnedEyes.Clear();
    }

    void OnDisable()
    {
        isHoldingDialogueCameraLock = false;
        ResetGlobalNpcStareAnimations();
        RestoreDisabledNpcNavAgents();
    }

    void OnDestroy()
    {
        ClearSpawnedEyes();
    }
}
