using UnityEngine;
using UnityEngine.InputSystem;

public class PerceptualAudioManager : MonoBehaviour
{
    public static PerceptualAudioManager Instance { get; private set; }

    public enum AudioPerceptionProfile
    {
        Normal = 0,
        Migraine = 3,
        Cannabis = 4,
        Shrooms = 6,
        Paranoid = 9
    }

    public enum ParanoidWhisperStage
    {
        Muted = 0,      // 完全停止（無幻聽低語）
        Mild = 1,       // 初期輕微（偶爾出現）
        Escalating = 2, // 階段性加重（任務階段 5 開始）
        Severe = 3      // 嚴重狀態（高頻率、貼耳壓迫）
    }

    [Header("1. 玩家自身音效（腳步聲設定）")]
    public AudioClip[] footstepClips;
    [Range(0f, 1f)]
    public float footstepBaseVolume = 0.65f;
    [Range(0.25f, 1.0f)]
    public float normalStepInterval = 0.48f;
    public float moveSpeedThreshold = 0.35f;

    [Header("2. 環境音效（展間背景音樂）")]
    public AudioClip ambientMusicClip;
    [Range(0f, 1f)]
    public float ambientBaseVolume = 0.40f;

    [Header("3. NPC 語音配音頻道設定")]
    [Range(0f, 1f)]
    public float npcVoiceBaseVolume = 0.95f;
    [Range(0.1f, 1f)]
    public float duckingMusicMultiplier = 0.45f;

    [Header("4. 被害妄想症：低沉壓抑人聲與階段性幻聽低語設定")]
    [Tooltip("被害妄想模式下 NPC 人聲音高（預設 0.84 = 低沉陰鬱但仍能清晰聽懂原話）")]
    [Range(0.65f, 1.0f)]
    public float paranoidVoicePitch = 0.84f;
    [Tooltip("被害妄想模式下 NPC 人聲低通濾波截止頻率（預設 1650 Hz）")]
    [Range(800f, 5000f)]
    public float paranoidVoiceLowPassCutoff = 1650f;
    [Tooltip("被害妄想模式下人聲密閉殘響濃度（預設 0.14）")]
    [Range(0f, 0.4f)]
    public float paranoidVoiceEchoWet = 0.14f;

    [Space(6)]
    [Tooltip("放入多段低語音檔（播放時不會顯示任何字幕）")]
    public AudioClip[] paranoidWhisperClips;
    [Tooltip("低語左右耳立體聲偏移強度（0.85 = 彷彿有人貼在左耳或右耳後方說話）")]
    [Range(0f, 1f)]
    public float whisperStereoSpread = 0.85f;

    [Header("4-1. 任務步驟自動連動（索引 0 = 第 1 步，索引 4 = 第 5 步）")]
    [Tooltip("勾選後，自動依照 TaskManager 步驟切換幻聽階段：步驟 5(索引4) 開始加重，完成步驟 6(進入索引6) 後暫時完全停止")]
    public bool autoSyncWhisperWithTaskStep = true;
    [Tooltip("第 5 階段之前的預設幻聽狀態（設為 Mild = 進遊戲即有四周黑邊與輕微壓迫，直到完成第 6 階段才進入 Muted 寧靜消散）")]
    public ParanoidWhisperStage beforeStep5Stage = ParanoidWhisperStage.Mild;
    [Tooltip("開始加重幻聽的任務步驟索引（預設 4 = 第 5 個任務階段）")]
    public int escalateStartStepIndex = 4;
    [Tooltip("完成第 6 階段後暫時停止幻聽的步驟索引（預設 6 = 完成索引 4 與索引 5 之後）")]
    public int temporaryStopStepIndex = 6;

    [Header("4-2. 各階段低語頻率與音量參數")]
    [Tooltip("【輕微階段】間隔秒數範圍 (X=最短, Y=最長) 與音量")]
    public Vector2 mildIntervalRange = new Vector2(16f, 26f);
    [Range(0f, 1f)] public float mildWhisperVolume = 0.45f;

    [Tooltip("【階段性加重（階段 5~6）】間隔秒數範圍 (X=最短, Y=最長) 與音量")]
    public Vector2 escalatingIntervalRange = new Vector2(6f, 12f);
    [Range(0f, 1f)] public float escalatingWhisperVolume = 0.78f;

    [Tooltip("【嚴重狀態（事件觸發）】間隔秒數範圍 (X=最短, Y=最長) 與音量")]
    public Vector2 severeIntervalRange = new Vector2(2.5f, 5.5f);
    [Range(0f, 1f)] public float severeWhisperVolume = 0.96f;

    [Header("5. 偵測玩家移動參考")]
    public Transform playerTransform;

    [Header("6. 聽覺扭曲參數微調")]
    public float audioTransitionSpeed = 2.2f;

    [Header("致幻蘑菇音效參數")]
    public float shroomPitchWaveSpeed = 1.3f;
    public float shroomPitchSwing = 0.22f;
    public float shroomFilterWaveSpeed = 0.8f;

    // 內部執行元件
    private CannabisAudioLayers airLayers;
    private float walkedMetres, sinceGrounded, sinceMotion;
    private const float StepGrace = .12f;
    private bool trackingWalk;
    private AudioSource footstepSource;
    private AudioLowPassFilter footstepLowPass;
    private AudioEchoFilter footstepEcho;

    private AudioSource ambientSource;
    private AudioLowPassFilter ambientLowPass;
    private AudioEchoFilter ambientEcho;

    private AudioSource voiceSource;
    private AudioLowPassFilter voiceLowPass;
    private AudioEchoFilter voiceEcho;

    private AudioSource whisperSource;
    private AudioLowPassFilter whisperLowPass;
    private AudioEchoFilter whisperEcho;

    private CharacterController cachedCharController;
    private Vector3 lastPlayerPos;
    private bool hasLastPos = false;
    private float stepCycleTimer = 0f;
    private int lastStepClipIndex = -1;

    private float nextWhisperCountdown = 6f;
    private int lastWhisperIndex = -1;
    private int escalatingBurstCount = 0;

    private AudioPerceptionProfile targetProfile = AudioPerceptionProfile.Normal;
    private ParanoidWhisperStage currentWhisperStage = ParanoidWhisperStage.Muted;
    private bool manualWhisperOverrideActive = false;
    private int lastObservedTaskStep = -999;

    public ParanoidWhisperStage CurrentWhisperStage => currentWhisperStage;

    private float currentStepPitch = 1f;
    private float currentAmbientPitch = 1f;
    private float currentVoicePitch = 1f;
    private float currentVoiceCutoff = 22000f;
    private float currentVoiceEchoWet = 0f;
    private float currentCutoff = 22000f;
    private float currentEchoWet = 0f;
    private float currentAmbientVolMultiplier = 1f;
    private float currentDuckingFactor = 1f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        SetupAudioChannels();
    }

    void Start()
    {
        LocatePlayerReference();
        SyncWithSelectedDefect();
        StartAmbientMusicIfReady();
        EvaluateTaskStepWhisperProgression(forceSync: true);
    }

    private void SetupAudioChannels()
    {
        // 1. 腳步聲頻道
        GameObject stepObj = new GameObject("PlayerFootstepChannel");
        stepObj.transform.SetParent(transform, false);
        footstepSource = stepObj.AddComponent<AudioSource>();
        footstepSource.playOnAwake = false;
        footstepSource.loop = false;
        footstepSource.spatialBlend = 0f;

        footstepLowPass = stepObj.AddComponent<AudioLowPassFilter>();
        footstepLowPass.cutoffFrequency = 22000f;

        footstepEcho = stepObj.AddComponent<AudioEchoFilter>();
        footstepEcho.delay = 220f;
        footstepEcho.decayRatio = 0.35f;
        footstepEcho.wetMix = 0f;
        footstepEcho.dryMix = 1f;

        // 2. 環境音樂頻道
        GameObject ambObj = new GameObject("AmbientMusicChannel");
        ambObj.transform.SetParent(transform, false);
        ambientSource = ambObj.AddComponent<AudioSource>();
        ambientSource.playOnAwake = false;
        ambientSource.loop = true;
        ambientSource.spatialBlend = 0f;
        ambientSource.volume = ambientBaseVolume;

        ambientLowPass = ambObj.AddComponent<AudioLowPassFilter>();
        ambientLowPass.cutoffFrequency = 22000f;

        ambientEcho = ambObj.AddComponent<AudioEchoFilter>();
        ambientEcho.delay = 260f;
        ambientEcho.decayRatio = 0.42f;
        ambientEcho.wetMix = 0f;
        ambientEcho.dryMix = 1f;

        // 3. NPC 語音頻道
        GameObject voiceObj = new GameObject("NpcVoiceChannel");
        voiceObj.transform.SetParent(transform, false);
        voiceSource = voiceObj.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.loop = false;
        voiceSource.spatialBlend = 0f;
        voiceSource.volume = npcVoiceBaseVolume;

        voiceLowPass = voiceObj.AddComponent<AudioLowPassFilter>();
        voiceLowPass.cutoffFrequency = 22000f;

        voiceEcho = voiceObj.AddComponent<AudioEchoFilter>();
        voiceEcho.delay = 240f;
        voiceEcho.decayRatio = 0.38f;
        voiceEcho.wetMix = 0f;
        voiceEcho.dryMix = 1f;

        // 4. 被害妄想症專屬：無字幕耳邊低語頻道
        GameObject whisperObj = new GameObject("ParanoidWhisperChannel");
        whisperObj.transform.SetParent(transform, false);
        whisperSource = whisperObj.AddComponent<AudioSource>();
        whisperSource.playOnAwake = false;
        whisperSource.loop = false;
        whisperSource.spatialBlend = 0f;
        whisperSource.volume = escalatingWhisperVolume;

        whisperLowPass = whisperObj.AddComponent<AudioLowPassFilter>();
        whisperLowPass.cutoffFrequency = 2400f;

        whisperEcho = whisperObj.AddComponent<AudioEchoFilter>();
        whisperEcho.delay = 85f;
        whisperEcho.decayRatio = 0.28f;
        whisperEcho.wetMix = 0.12f;
        whisperEcho.dryMix = 1f;
    }

    private void LocatePlayerReference()
    {
        if (playerTransform == null)
        {
            CharacterController cc = FindAnyObjectByType<CharacterController>();
            if (cc != null)
            {
                cachedCharController = cc;
                playerTransform = cc.transform;
            }
        }
        else
        {
            cachedCharController = playerTransform.GetComponent<CharacterController>();
        }

        if (playerTransform != null)
        {
            lastPlayerPos = playerTransform.position;
            hasLastPos = true;
        }
    }

    public void SyncWithSelectedDefect()
    {
        int defect = PlayerPrefs.GetInt("SelectedDefect", 0);
        SetDefectId(defect);
    }

    public void SetDefectId(int defectId)
    {
        AudioPerceptionProfile previous = targetProfile;

        switch (defectId)
        {
            case 3:
                targetProfile = AudioPerceptionProfile.Migraine;
                break;
            case 4:
                targetProfile = AudioPerceptionProfile.Cannabis;
                break;
            case 6:
                targetProfile = AudioPerceptionProfile.Shrooms;
                break;
            case VisualEffectManager.GroupDefectId:
                // 小組情境使用正常人聲，心跳與環境對話由獨立音軌控制。
                targetProfile = AudioPerceptionProfile.Normal;
                break;
            default:
                targetProfile = AudioPerceptionProfile.Normal;
                break;
        }

        if (targetProfile == AudioPerceptionProfile.Paranoid && previous != AudioPerceptionProfile.Paranoid)
        {
            EvaluateTaskStepWhisperProgression(forceSync: true);
        }
        else if (targetProfile != AudioPerceptionProfile.Paranoid && whisperSource != null && whisperSource.isPlaying)
        {
            whisperSource.Stop();
        }
    }

    // =========================================================================
    // 供外部事件腳本或 UnityEvent 呼叫的被害妄想幻聽階段控制 API
    // =========================================================================

    /// <summary>
    /// 切換被害妄想幻聽階段（會覆寫任務步驟自動判斷，直到呼叫 ClearManualWhisperOverride）
    /// </summary>
    public void SetParanoidWhisperStage(ParanoidWhisperStage newStage)
    {
        manualWhisperOverrideActive = true;
        ApplyWhisperStageInternal(newStage, immediateTriggerIfActive: (newStage == ParanoidWhisperStage.Severe));
    }

    /// <summary>
    /// 【供事件腳本呼叫】立刻將幻聽拉回「嚴重狀態」，並馬上觸發第一聲低語
    /// </summary>
    public void SetParanoidSevereState()
    {
        SetParanoidWhisperStage(ParanoidWhisperStage.Severe);
    }

    /// <summary>
    /// 【供事件腳本呼叫】立刻暫時完全停止所有幻聽低語
    /// </summary>
    public void MuteParanoidWhispers()
    {
        SetParanoidWhisperStage(ParanoidWhisperStage.Muted);
    }

    /// <summary>
    /// 解除手動覆寫，重新交由 TaskManager 任務步驟自動決定幻聽階段
    /// </summary>
    public void ClearManualWhisperOverride()
    {
        manualWhisperOverrideActive = false;
        EvaluateTaskStepWhisperProgression(forceSync: true);
    }

    private void ApplyWhisperStageInternal(ParanoidWhisperStage newStage, bool immediateTriggerIfActive)
    {
        if (currentWhisperStage == newStage && !immediateTriggerIfActive)
            return;

        currentWhisperStage = newStage;

        if (newStage == ParanoidWhisperStage.Muted)
        {
            if (whisperSource != null && whisperSource.isPlaying)
                whisperSource.Stop();
            return;
        }

        if (newStage == ParanoidWhisperStage.Escalating)
            escalatingBurstCount = 0;

        if (immediateTriggerIfActive && targetProfile == AudioPerceptionProfile.Paranoid)
        {
            nextWhisperCountdown = 0.35f;
        }
        else
        {
            ScheduleNextWhisper(initialEntry: true);
        }
    }

    private void EvaluateTaskStepWhisperProgression(bool forceSync)
    {
        if (!autoSyncWhisperWithTaskStep || manualWhisperOverrideActive) return;

        TaskManager taskMgr = TaskManager.Instance != null
            ? TaskManager.Instance
            : FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);

        if (taskMgr == null) return;

        int curStep = taskMgr.CurrentStepIndex;
        bool completedAll = taskMgr.IsTaskCompleted;

        if (!forceSync && curStep == lastObservedTaskStep && !completedAll)
            return;

        lastObservedTaskStep = curStep;

        ParanoidWhisperStage targetStage;
        if (completedAll || curStep >= temporaryStopStepIndex)
        {
            // 完成第 6 階段後暫時完全停止幻聽
            targetStage = ParanoidWhisperStage.Muted;
        }
        else if (curStep >= escalateStartStepIndex)
        {
            // 從任務階段 5（索引 4）開始進入階段性加重
            targetStage = ParanoidWhisperStage.Escalating;
        }
        else
        {
            targetStage = beforeStep5Stage;
        }

        ApplyWhisperStageInternal(targetStage, immediateTriggerIfActive: false);
    }

    // =========================================================================

    public void StartAmbientMusicIfReady()
    {
        if (ambientSource != null && ambientMusicClip != null && !ambientSource.isPlaying)
        {
            ambientSource.clip = ambientMusicClip;
            ambientSource.Play();
        }
    }

    private AudioSource secondVoice;
    private float overlapStart, clerkGain, secondGain;
    private bool overlapStarted, voicesPaused;

    // 字幕與第二軌使用同一個播放位置。負值表示尚未念到姓名，沒有排程時回傳 null。
    internal float? NameOverlapProgress
    {
        get
        {
            if (!secondVoice || !secondVoice.clip) return null;
            return overlapStarted ? secondVoice.time / Mathf.Max(0.001f, secondVoice.clip.length) : -1f;
        }
    }

    // 只由委託最後一句觸發，依實際播放位置對齊姓名，跳句會取消。
    internal void OverlapSpokenName(AudioClip name, float start, float clerk, float other)
    {
        if (name == null || voiceSource == null || !voiceSource.isPlaying ||
            start >= voiceSource.clip.length) return;

        if (secondVoice == null)
        {
            var child = new GameObject("OverlappingName");
            child.transform.SetParent(transform, false);
            secondVoice = child.AddComponent<AudioSource>();
            secondVoice.playOnAwake = false;
            secondVoice.outputAudioMixerGroup = voiceSource.outputAudioMixerGroup;
            secondVoice.spatialBlend = 0f;
        }
        secondVoice.clip = name;
        overlapStart = Mathf.Max(0f, start);
        clerkGain = Mathf.Clamp01(clerk);
        secondGain = Mathf.Min(Mathf.Clamp01(other), 1f - clerkGain);
        overlapStarted = false;
    }

    private void UpdateNameOverlap()
    {
        if (secondVoice == null || secondVoice.clip == null) return;
        bool paused = Time.timeScale <= 0f;
        if (paused != voicesPaused)
        {
            voicesPaused = paused;
            if (paused) { voiceSource.Pause(); secondVoice.Pause(); }
            else { voiceSource.UnPause(); secondVoice.UnPause(); }
        }
        if (paused) return;
        if (!voiceSource.isPlaying || (overlapStarted && !secondVoice.isPlaying))
        {
            ClearNameOverlap();
            return;
        }

        if (voiceSource.time < overlapStart) return;
        if (!overlapStarted)
        {
            overlapStarted = true;
            secondVoice.volume = 0f;
            secondVoice.Play();
        }
        float t = secondVoice.time;
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Min(t, secondVoice.clip.length - t) / 0.045f);
        voiceSource.volume = npcVoiceBaseVolume * Mathf.Lerp(1f, clerkGain, blend);
        secondVoice.volume = npcVoiceBaseVolume * secondGain * blend;
    }

    private void ClearNameOverlap()
    {
        if (secondVoice == null || secondVoice.clip == null) return;
        secondVoice.Stop();
        secondVoice.clip = null;
        voicesPaused = false;
        voiceSource.volume = npcVoiceBaseVolume;
    }

    private CannabisPerceptionController Perception =>
        targetProfile == AudioPerceptionProfile.Cannabis ? CannabisPerceptionController.Active : null;

    private void RefreshAirLayers()
    {
        if (Perception)
        {
            if (airLayers == null) airLayers = new CannabisAudioLayers(transform);
        }
        else ReleaseAirLayers();
    }

    private void ReleaseAirLayers()
    {
        if (airLayers == null) return;
        airLayers.Dispose();
        airLayers = null;
        walkedMetres = stepCycleTimer = 0;
        sinceGrounded = sinceMotion = StepGrace;
        trackingWalk = false;
        currentAmbientVolMultiplier = currentStepPitch = 1f;
        if (ambientSource) ambientSource.volume = ambientBaseVolume * currentDuckingFactor;
        if (voiceSource) voiceSource.volume = npcVoiceBaseVolume;
    }

    private void OnDisable() => ReleaseAirLayers();

    internal void PrepareUpcomingVoices(System.Collections.Generic.Queue<DialogueLine> lines) =>
        airLayers?.LookAhead(lines);

    public void PlayNpcVoice(AudioClip clip)
    {
        if (voiceSource == null) return;

        ClearNameOverlap();
        voiceSource.Stop();
        RefreshAirLayers();
        airLayers?.StopVoice();
        if (clip == null) return;

        if (targetProfile == AudioPerceptionProfile.Paranoid)
            currentVoicePitch = paranoidVoicePitch;

        voiceSource.clip = clip;
        voiceSource.volume = npcVoiceBaseVolume;
        if (airLayers != null)
        {
            currentVoicePitch = 1f;
            var sound = Perception.Sound;
            voiceSource.volume *= sound.voiceLevel;
            airLayers.BeginVoice(sound, clip, voiceSource.volume);
        }
        voiceSource.pitch = currentVoicePitch;
        voiceSource.Play();
    }

    public void StopNpcVoice()
    {
        ClearNameOverlap();
        if (voiceSource != null) voiceSource.Stop();
        airLayers?.StopVoice();
    }

    internal float GroupTension { get; set; }

    void Update()
    {
        if (ambientSource != null && ambientMusicClip != null && !ambientSource.isPlaying)
        {
            bool anyInput = (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) ||
                            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            if (anyInput)
                ambientSource.Play();
        }

        EvaluateTaskStepWhisperProgression(forceSync: false);
        UpdatePerceptualAudioDSP();
        UpdateNameOverlap();
        if (!Perception) UpdatePlayerFootsteps();
        UpdateParanoidWhispers();
    }

    private void UpdatePerceptualAudioDSP()
    {
        RefreshAirLayers();
        var perception = Perception;
        float dt = Time.deltaTime;
        float desiredStepPitch = 1.0f;
        float desiredAmbPitch = 1.0f;
        float desiredVoicePitch = 1.0f;
        float desiredVoiceCutoff = 22000f;
        float desiredVoiceEchoWet = 0f;
        float desiredCutoff = 22000f;
        float desiredEchoWet = 0f;
        float desiredVolMult = 1.0f;

        switch (targetProfile)
        {
            case AudioPerceptionProfile.Cannabis:
                if (perception)
                {
                    desiredVolMult = perception.Sound.musicGain;
                    desiredStepPitch = perception.Sound.stepPitch;
                }
                break;

            case AudioPerceptionProfile.Shrooms:
                float wave = Mathf.Sin(Time.time * shroomPitchWaveSpeed);
                float filterWave = 0.5f + 0.5f * Mathf.Sin(Time.time * shroomFilterWaveSpeed);
                desiredStepPitch = 1.05f + wave * shroomPitchSwing;
                desiredAmbPitch = 1.0f + Mathf.Sin(Time.time * shroomPitchWaveSpeed * 0.75f) * (shroomPitchSwing * 0.8f);
                desiredVoicePitch = 1.02f + Mathf.Sin(Time.time * shroomPitchWaveSpeed * 0.9f) * (shroomPitchSwing * 0.85f);
                desiredCutoff = Mathf.Lerp(1100f, 16000f, filterWave);
                desiredVoiceCutoff = Mathf.Max(1200f, desiredCutoff);
                desiredEchoWet = 0.30f;
                desiredVoiceEchoWet = 0.26f;
                desiredVolMult = 1.0f;

                footstepEcho.delay = 180f;
                footstepEcho.decayRatio = 0.32f;
                ambientEcho.delay = 220f;
                ambientEcho.decayRatio = 0.36f;
                voiceEcho.delay = 200f;
                voiceEcho.decayRatio = 0.34f;
                break;

            case AudioPerceptionProfile.Migraine:
                desiredStepPitch = 0.90f;
                desiredAmbPitch = 0.94f;
                desiredVoicePitch = 0.92f;
                desiredCutoff = 1400f;
                desiredVoiceCutoff = 1800f;
                desiredEchoWet = 0.12f;
                desiredVoiceEchoWet = 0.10f;
                desiredVolMult = 0.72f;
                break;

            case AudioPerceptionProfile.Paranoid:
                desiredStepPitch = 0.96f;
                desiredAmbPitch = 0.88f;
                desiredVoicePitch = paranoidVoicePitch;
                desiredCutoff = 2200f;
                desiredVoiceCutoff = paranoidVoiceLowPassCutoff;
                desiredEchoWet = 0.10f;
                desiredVoiceEchoWet = paranoidVoiceEchoWet;
                desiredVolMult = 0.60f;

                voiceEcho.delay = 65f;
                voiceEcho.decayRatio = 0.25f;
                break;

            case AudioPerceptionProfile.Normal:
            default:
                desiredStepPitch = 1.0f;
                desiredAmbPitch = 1.0f;
                desiredVoicePitch = 1.0f;
                desiredCutoff = 22000f;
                desiredVoiceCutoff = 22000f;
                desiredEchoWet = 0f;
                desiredVoiceEchoWet = 0f;
                desiredVolMult = 1.0f;
                break;
        }

        float lerpT = Mathf.Clamp01(audioTransitionSpeed * dt);
        currentStepPitch = Mathf.Lerp(currentStepPitch, desiredStepPitch, lerpT);
        currentAmbientPitch = Mathf.Lerp(currentAmbientPitch, desiredAmbPitch, lerpT);
        currentVoicePitch = Mathf.Lerp(currentVoicePitch, desiredVoicePitch, lerpT);
        currentVoiceCutoff = Mathf.Lerp(currentVoiceCutoff, desiredVoiceCutoff, lerpT);
        currentVoiceEchoWet = Mathf.Lerp(currentVoiceEchoWet, desiredVoiceEchoWet, lerpT);
        currentCutoff = Mathf.Lerp(currentCutoff, desiredCutoff, lerpT);
        currentEchoWet = Mathf.Lerp(currentEchoWet, desiredEchoWet, lerpT);
        currentAmbientVolMultiplier = Mathf.Lerp(currentAmbientVolMultiplier, desiredVolMult, lerpT);

        bool isNpcSpeaking = (voiceSource != null && voiceSource.isPlaying);
        bool isWhispering = (whisperSource != null && whisperSource.isPlaying);
        float targetDucking = (isNpcSpeaking || isWhispering) ? duckingMusicMultiplier : 1.0f;
        currentDuckingFactor = Mathf.Lerp(currentDuckingFactor, targetDucking, Mathf.Clamp01(6f * dt));

        if (voiceSource != null)
        {
            voiceSource.pitch = currentVoicePitch;
            voiceSource.volume = npcVoiceBaseVolume * (perception ? perception.Sound.voiceLevel : 1f);
        }

        if (ambientSource != null)
        {
            ambientSource.pitch = currentAmbientPitch;
            float volume = ambientBaseVolume * currentAmbientVolMultiplier * currentDuckingFactor * (1f - .28f * GroupTension);
            if (airLayers != null)
                airLayers.Mix(perception.Sound, ambientSource, Mathf.Clamp01(volume * perception.Ambience), voiceSource);
            else ambientSource.volume = volume;
        }
        if (ambientLowPass != null) ambientLowPass.cutoffFrequency = currentCutoff;
        if (ambientEcho != null) ambientEcho.wetMix = currentEchoWet;

        if (footstepLowPass != null) footstepLowPass.cutoffFrequency = currentCutoff;
        if (footstepEcho != null) footstepEcho.wetMix = currentEchoWet * 1.15f;

        if (voiceLowPass != null) voiceLowPass.cutoffFrequency = currentVoiceCutoff;
        if (voiceEcho != null) voiceEcho.wetMix = currentVoiceEchoWet;
    }

    private void UpdateParanoidWhispers()
    {
        if (targetProfile != AudioPerceptionProfile.Paranoid) return;
        if (currentWhisperStage == ParanoidWhisperStage.Muted) return;
        if (Time.timeScale == 0f || whisperSource == null) return;
        if (paranoidWhisperClips == null || paranoidWhisperClips.Length == 0) return;

        // 避免在 NPC 說話或上一句低語還沒播完時重疊干擾
        if (whisperSource.isPlaying || (voiceSource != null && voiceSource.isPlaying))
            return;

        nextWhisperCountdown -= Time.deltaTime;
        if (nextWhisperCountdown <= 0f)
        {
            TriggerRandomWhisper();
            ScheduleNextWhisper(initialEntry: false);
        }
    }

    private void ScheduleNextWhisper(bool initialEntry)
    {
        Vector2 range;
        switch (currentWhisperStage)
        {
            case ParanoidWhisperStage.Mild:
                range = mildIntervalRange;
                break;

            case ParanoidWhisperStage.Escalating:
                // 在「階段性加重」模式中，每觸發一次就再縮短一點間隔，營造步步逼近的壓迫感
                float escalationFactor = Mathf.Clamp01(escalatingBurstCount * 0.18f);
                float minEsc = Mathf.Lerp(escalatingIntervalRange.y, escalatingIntervalRange.x, escalationFactor);
                float maxEsc = Mathf.Lerp(escalatingIntervalRange.y * 1.15f, escalatingIntervalRange.x * 1.35f, escalationFactor);
                range = new Vector2(minEsc, maxEsc);
                escalatingBurstCount++;
                break;

            case ParanoidWhisperStage.Severe:
                range = severeIntervalRange;
                break;

            case ParanoidWhisperStage.Muted:
            default:
                nextWhisperCountdown = 999f;
                return;
        }

        float minSec = Mathf.Max(0.8f, Mathf.Min(range.x, range.y));
        float maxSec = Mathf.Max(minSec, Mathf.Max(range.x, range.y));
        nextWhisperCountdown = initialEntry ? Mathf.Min(2.5f, minSec * 0.5f) : Random.Range(minSec, maxSec);
    }

    public void TriggerRandomWhisper()
    {
        if (whisperSource == null || paranoidWhisperClips == null || paranoidWhisperClips.Length == 0) return;
        if (currentWhisperStage == ParanoidWhisperStage.Muted) return;

        int idx = Random.Range(0, paranoidWhisperClips.Length);
        if (paranoidWhisperClips.Length > 1 && idx == lastWhisperIndex)
            idx = (idx + 1) % paranoidWhisperClips.Length;
        lastWhisperIndex = idx;

        AudioClip clip = paranoidWhisperClips[idx];
        if (clip == null) return;

        float targetVol = mildWhisperVolume;
        float pitchMin = 0.88f;
        float pitchMax = 0.96f;
        float echoWet = 0.08f;

        if (currentWhisperStage == ParanoidWhisperStage.Escalating)
        {
            float escalationFactor = Mathf.Clamp01(escalatingBurstCount * 0.18f);
            targetVol = Mathf.Lerp(mildWhisperVolume + 0.15f, escalatingWhisperVolume, escalationFactor);
            pitchMin = 0.84f;
            pitchMax = 0.93f;
            echoWet = 0.16f;
        }
        else if (currentWhisperStage == ParanoidWhisperStage.Severe)
        {
            targetVol = severeWhisperVolume;
            pitchMin = 0.78f;
            pitchMax = 0.88f;
            echoWet = 0.28f;
        }

        float sideSign = (Random.value < 0.5f) ? -1f : 1f;
        whisperSource.panStereo = sideSign * whisperStereoSpread;
        whisperSource.pitch = Random.Range(pitchMin, pitchMax);
        whisperSource.volume = targetVol;

        if (whisperEcho != null)
            whisperEcho.wetMix = echoWet;

        whisperSource.clip = clip;
        whisperSource.Play();
    }

    private void LateUpdate()
    {
        var perception = Perception;
        if (!perception) return;
        // 玩家水平與重力分兩次 Move，最後一次的 velocity 可能只有垂直分量。
        if (!playerTransform) LocatePlayerReference();
        if (!playerTransform) return;
        Vector3 pos = playerTransform.position;
        Vector3 delta = pos - lastPlayerPos;
        delta.y = 0;
        lastPlayerPos = pos;
        float dt = Time.deltaTime;
        bool blocked = dt <= 0 || PauseMenuManager.IsMenuOpen || DialogueManager.IsDialogueOpen;
        float metres = delta.magnitude;
        if (blocked || !trackingWalk || metres > 12f * dt + .05f)
        {
            trackingWalk = !blocked;
            sinceMotion = sinceGrounded = StepGrace;
            walkedMetres = 0;
            perception.UpdateStepFocus(false, dt);
            return;
        }

        // 很短的幀可能低於 CharacterController.minMoveDistance，跨過地板接縫也會短暫失去接地。
        // 允許保留部分步距，但只有實際移動才會發聲。
        sinceGrounded = !cachedCharController || cachedCharController.isGrounded ? 0 : sinceGrounded + dt;
        bool moved = metres > Mathf.Max(.06f, moveSpeedThreshold) * dt && sinceGrounded < StepGrace;
        sinceMotion = moved ? 0 : sinceMotion + dt;
        bool walking = sinceMotion < StepGrace && sinceGrounded < StepGrace;
        perception.UpdateStepFocus(walking, dt);
        if (!walking) walkedMetres = 0;
        if (!moved) return;
        float stride = Mathf.Max(.1f, perception.Sound.stride);
        walkedMetres += metres;
        if (walkedMetres >= stride)
        {
            walkedMetres %= stride;
            PlayOneFootstep();
        }
    }

    private void UpdatePlayerFootsteps()
    {
        if (Time.timeScale == 0f || DialogueManager.IsDialogueOpen)
        {
            stepCycleTimer = 0f;
            if (playerTransform != null)
                lastPlayerPos = playerTransform.position;
            return;
        }

        if (playerTransform == null)
        {
            LocatePlayerReference();
            return;
        }

        float horizontalSpeed = 0f;
        bool isGrounded = true;

        if (cachedCharController != null)
        {
            Vector3 vel = cachedCharController.velocity;
            vel.y = 0f;
            horizontalSpeed = vel.magnitude;
            isGrounded = cachedCharController.isGrounded;
        }
        else if (hasLastPos && Time.deltaTime > 0f)
        {
            Vector3 delta = playerTransform.position - lastPlayerPos;
            delta.y = 0f;
            horizontalSpeed = delta.magnitude / Time.deltaTime;
        }

        lastPlayerPos = playerTransform.position;
        hasLastPos = true;

        if (isGrounded && horizontalSpeed >= moveSpeedThreshold)
        {
            stepCycleTimer += Time.deltaTime;

            if (stepCycleTimer >= normalStepInterval)
            {
                stepCycleTimer -= normalStepInterval;
                PlayOneFootstep();
            }
        }
        else
        {
            stepCycleTimer = Mathf.Min(stepCycleTimer, normalStepInterval * 0.6f);
        }
    }

    public void PlayOneFootstep()
    {
        if (footstepSource == null || footstepClips == null || footstepClips.Length == 0) return;

        int clipIdx = 0;
        if (footstepClips.Length > 1)
        {
            clipIdx = Random.Range(0, footstepClips.Length);
            if (clipIdx == lastStepClipIndex)
                clipIdx = (clipIdx + 1) % footstepClips.Length;
        }
        lastStepClipIndex = clipIdx;

        AudioClip clip = footstepClips[clipIdx];
        if (clip == null) return;

        float microJitter = Random.Range(-0.04f, 0.04f);
        footstepSource.pitch = Mathf.Clamp(currentStepPitch + microJitter, 0.4f, 2.0f);
        var perception = Perception;
        float volume = footstepBaseVolume;
        if (perception && airLayers != null)
        {
            var balanced = airLayers.Step(clip, perception.Sound.stepBalance);
            if (balanced)
            {
                clip = balanced;
                volume *= Mathf.Lerp(1f, .62f, perception.Sound.stepBalance);
            }
            volume = Mathf.Clamp01(volume * perception.StepGain);
        }
        footstepSource.PlayOneShot(clip, volume);
    }
}
