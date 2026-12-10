using UnityEngine;
using UnityEngine.InputSystem;

public class PerceptualAudioManager : MonoBehaviour
{
    public static PerceptualAudioManager Instance { get; private set; }

    public enum AudioPerceptionProfile
    {
        Normal = 0,
        Migraine = 3,
        Ketamine = 4,
        Shrooms = 6,
        Paranoid = 9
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

    [Header("4. 被害妄想症：低沉壓抑人聲與隨機低語設定")]
    [Tooltip("被害妄想模式下 NPC 人聲音高（預設 0.84 = 低沉陰鬱但仍能清晰聽懂原話）")]
    [Range(0.65f, 1.0f)]
    public float paranoidVoicePitch = 0.84f;
    [Tooltip("被害妄想模式下 NPC 人聲低通濾波截止頻率（預設 1650 Hz，削去明快高頻增加悶沉壓迫感）")]
    [Range(800f, 5000f)]
    public float paranoidVoiceLowPassCutoff = 1650f;
    [Tooltip("被害妄想模式下人聲密閉殘響濃度（預設 0.14）")]
    [Range(0f, 0.4f)]
    public float paranoidVoiceEchoWet = 0.14f;

    [Space(6)]
    [Tooltip("放入多段低語音檔（例如：『有人在監視你』、『這不是真的』、『別相信他們』），播放時不會顯示任何字幕")]
    public AudioClip[] paranoidWhisperClips;
    [Range(0f, 1f)]
    public float whisperVolume = 0.72f;
    [Range(4f, 30f)]
    public float whisperMinInterval = 10f;
    [Range(8f, 60f)]
    public float whisperMaxInterval = 22f;
    [Range(0f, 1f)]
    public float whisperStereoSpread = 0.85f;

    [Header("5. 偵測玩家移動參考")]
    public Transform playerTransform;

    [Header("6. 聽覺扭曲參數微調")]
    public float audioTransitionSpeed = 2.2f;

    [Header("K他命解離音效參數")]
    public float ketamineFootstepPitch = 0.72f;
    public float ketamineAmbientPitch = 0.76f;
    public float ketamineVoicePitch = 0.78f;
    public float ketamineLowPassCutoff = 650f;
    public float ketamineEchoDelayMs = 260f;
    [Range(0f, 0.8f)]
    public float ketamineEchoDecay = 0.42f;

    [Header("致幻蘑菇音效參數")]
    public float shroomPitchWaveSpeed = 1.3f;
    public float shroomPitchSwing = 0.22f;
    public float shroomFilterWaveSpeed = 0.8f;

    // 內部執行元件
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

    private CharacterController cachedCharController;
    private Vector3 lastPlayerPos;
    private bool hasLastPos = false;
    private float stepCycleTimer = 0f;
    private int lastStepClipIndex = -1;

    private float nextWhisperCountdown = 8f;
    private int lastWhisperIndex = -1;

    private AudioPerceptionProfile targetProfile = AudioPerceptionProfile.Normal;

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
        ScheduleNextWhisper(initialDelay: true);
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
        whisperSource.volume = whisperVolume;

        whisperLowPass = whisperObj.AddComponent<AudioLowPassFilter>();
        whisperLowPass.cutoffFrequency = 2400f;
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
                targetProfile = AudioPerceptionProfile.Ketamine;
                break;
            case 6:
                targetProfile = AudioPerceptionProfile.Shrooms;
                break;
            case 9:
                targetProfile = AudioPerceptionProfile.Paranoid;
                break;
            default:
                targetProfile = AudioPerceptionProfile.Normal;
                break;
        }

        if (targetProfile == AudioPerceptionProfile.Paranoid && previous != AudioPerceptionProfile.Paranoid)
        {
            ScheduleNextWhisper(initialDelay: true);
        }
        else if (targetProfile != AudioPerceptionProfile.Paranoid && whisperSource != null && whisperSource.isPlaying)
        {
            whisperSource.Stop();
        }
    }

    public void StartAmbientMusicIfReady()
    {
        if (ambientSource != null && ambientMusicClip != null && !ambientSource.isPlaying)
        {
            ambientSource.clip = ambientMusicClip;
            ambientSource.Play();
        }
    }

    public void PlayNpcVoice(AudioClip clip)
    {
        if (voiceSource == null) return;

        voiceSource.Stop();
        if (clip == null) return;

        // 若處於被害妄想模式，立即套用低沉音高確保開頭第一個字就有壓抑感
        if (targetProfile == AudioPerceptionProfile.Paranoid)
            currentVoicePitch = paranoidVoicePitch;

        voiceSource.clip = clip;
        voiceSource.pitch = currentVoicePitch;
        voiceSource.volume = npcVoiceBaseVolume;
        voiceSource.Play();
    }

    public void StopNpcVoice()
    {
        if (voiceSource != null && voiceSource.isPlaying)
            voiceSource.Stop();
    }

    void Update()
    {
        if (ambientSource != null && ambientMusicClip != null && !ambientSource.isPlaying)
        {
            bool anyInput = (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) ||
                            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            if (anyInput)
                ambientSource.Play();
        }

        UpdatePerceptualAudioDSP();
        UpdatePlayerFootsteps();
        UpdateParanoidWhispers();
    }

    private void UpdatePerceptualAudioDSP()
    {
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
            case AudioPerceptionProfile.Ketamine:
                desiredStepPitch = ketamineFootstepPitch;
                desiredAmbPitch = ketamineAmbientPitch;
                desiredVoicePitch = ketamineVoicePitch;
                desiredCutoff = ketamineLowPassCutoff;
                desiredVoiceCutoff = Mathf.Max(950f, ketamineLowPassCutoff * 1.35f);
                desiredEchoWet = 0.55f;
                desiredVoiceEchoWet = 0.50f;
                desiredVolMult = 0.85f;

                footstepEcho.delay = ketamineEchoDelayMs;
                footstepEcho.decayRatio = ketamineEchoDecay;
                ambientEcho.delay = ketamineEchoDelayMs * 1.15f;
                ambientEcho.decayRatio = ketamineEchoDecay;
                voiceEcho.delay = ketamineEchoDelayMs * 1.1f;
                voiceEcho.decayRatio = ketamineEchoDecay;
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
                // 被害妄想症：語音內容完全不變，但人聲壓低音高（0.84）＋ 削去明快高頻（1650 Hz）＋ 狹窄空間反射，製造低沉壓抑感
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

        if (ambientSource != null)
        {
            ambientSource.pitch = currentAmbientPitch;
            ambientSource.volume = ambientBaseVolume * currentAmbientVolMultiplier * currentDuckingFactor;
        }
        if (ambientLowPass != null) ambientLowPass.cutoffFrequency = currentCutoff;
        if (ambientEcho != null) ambientEcho.wetMix = currentEchoWet;

        if (footstepLowPass != null) footstepLowPass.cutoffFrequency = currentCutoff;
        if (footstepEcho != null) footstepEcho.wetMix = currentEchoWet * 1.15f;

        if (voiceSource != null)
        {
            voiceSource.pitch = currentVoicePitch;
            voiceSource.volume = npcVoiceBaseVolume;
        }
        if (voiceLowPass != null) voiceLowPass.cutoffFrequency = currentVoiceCutoff;
        if (voiceEcho != null) voiceEcho.wetMix = currentVoiceEchoWet;
    }

    private void UpdateParanoidWhispers()
    {
        if (targetProfile != AudioPerceptionProfile.Paranoid) return;
        if (Time.timeScale == 0f || whisperSource == null) return;
        if (paranoidWhisperClips == null || paranoidWhisperClips.Length == 0) return;

        if (whisperSource.isPlaying || (voiceSource != null && voiceSource.isPlaying))
            return;

        nextWhisperCountdown -= Time.deltaTime;
        if (nextWhisperCountdown <= 0f)
        {
            TriggerRandomWhisper();
            ScheduleNextWhisper(initialDelay: false);
        }
    }

    private void ScheduleNextWhisper(bool initialDelay)
    {
        float minSec = Mathf.Min(whisperMinInterval, whisperMaxInterval);
        float maxSec = Mathf.Max(whisperMinInterval, whisperMaxInterval);
        nextWhisperCountdown = initialDelay ? Random.Range(4f, Mathf.Max(5f, minSec)) : Random.Range(minSec, maxSec);
    }

    public void TriggerRandomWhisper()
    {
        if (whisperSource == null || paranoidWhisperClips == null || paranoidWhisperClips.Length == 0) return;

        int idx = Random.Range(0, paranoidWhisperClips.Length);
        if (paranoidWhisperClips.Length > 1 && idx == lastWhisperIndex)
            idx = (idx + 1) % paranoidWhisperClips.Length;
        lastWhisperIndex = idx;

        AudioClip clip = paranoidWhisperClips[idx];
        if (clip == null) return;

        float sideSign = (Random.value < 0.5f) ? -1f : 1f;
        whisperSource.panStereo = sideSign * whisperStereoSpread;
        // 耳邊低語同步壓低音高，增強陰沉逼近感
        whisperSource.pitch = Random.Range(0.85f, 0.94f);
        whisperSource.volume = whisperVolume;
        whisperSource.clip = clip;
        whisperSource.Play();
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
            float paceMultiplier = (targetProfile == AudioPerceptionProfile.Ketamine) ? 0.72f : 1.0f;
            stepCycleTimer += Time.deltaTime * paceMultiplier;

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
        footstepSource.PlayOneShot(clip, footstepBaseVolume);
    }
}