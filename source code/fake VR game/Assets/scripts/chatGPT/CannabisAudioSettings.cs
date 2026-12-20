using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

[Serializable]
public sealed class CannabisAudioSettings
{
    [Header("展館音樂｜原音與輕盈版")]
    [Tooltip("對應原曲的完整立體聲混音。換曲時請同時換成等長的版本或留空。")]
    public AudioClip airMusic;
    [Range(0, 1)] public float musicMix = 1f;
    [Tooltip("乘上原本的背景音量，仍會隨配音與腳步自動降低。")]
    [Range(0, 4)] public float musicGain = 2.65f;

    [Header("NPC｜保留中央原聲，疊加立體聲空間")]
    [Tooltip("原本配音音量的倍率，同時調整原聲與尾韻。建議保留餘裕，避免混音超過峰值。")]
    [Range(0, 1)] public float voiceLevel = .82f;
    [Range(0, 1)] public float voiceSpace = 1f;
    [Tooltip("下列參數從下一句開始生效。")]
    [Range(0, 1)] public float voiceWidth = 1f;
    [Range(0, .4f)] public float earlyReflection = .21f;
    [Range(0, .8f)] public float tailGain = .69f;
    [Range(.3f, 3)] public float tailSeconds = 2f;
    [Range(15, 90)] public float preDelayMs = 48f;

    [Header("腳步｜音量補償與步距")]
    [Tooltip("平衡不同錄音的音量，保留原始檔案。")]
    [Range(0, 1)] public float stepBalance = 1f;
    [Range(.7f, 1.1f)] public float stepPitch = .94f;
    [Tooltip("每走幾公尺播放一次。步行、衝刺與減速期間依實際位移調整節奏。")]
    [Range(.6f, 2.2f)] public float stride = 1.48f;
}

// 使用額外聲道，永遠不覆寫場景的配音引用。Web 端也能用非串流 PCM 播放。
internal sealed class CannabisAudioLayers : IDisposable
{
    private readonly AudioSource music, space;
    private readonly Dictionary<AudioClip, AudioClip> steps = new();
    private readonly CannabisVoiceCache voices = new();
    private AudioClip waiting;
    private int voiceStartFrame = -1;
    private float currentMix;
    private float lastBalance = -1;

    public CannabisAudioLayers(Transform parent)
    {
        music = Channel(parent, "CannabisMusic", true);
        space = Channel(parent, "CannabisVoiceSpace", false);
    }

    private static AudioSource Channel(Transform parent, string name, bool loop)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var source = obj.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.volume = 0;
        source.spatialBlend = 0;
        return source;
    }

    public void Mix(CannabisAudioSettings settings, AudioSource original, float level, AudioSource voice)
    {
        AudioClip air = settings.airMusic;
        if (music.clip != air)
        {
            music.Stop();
            music.clip = air;
            currentMix = 0;
        }
        if (air && original.clip && original.isPlaying && (currentMix > 0 || settings.musicMix > 0))
        {
            if (air.loadState == AudioDataLoadState.Unloaded) air.LoadAudioData();
            if (!music.isPlaying && air.loadState == AudioDataLoadState.Loaded && air.length > 0)
            {
                music.time = Mathf.Repeat(original.time, air.length);
                music.Play();
            }
            if (music.pitch != original.pitch) music.pitch = original.pitch;
        }
        else if (music.isPlaying) music.Stop();

        // 異步載入完成前維持原曲，避免進場短暫無聲。
        currentMix = Mathf.MoveTowards(currentMix, music.isPlaying ? settings.musicMix : 0f, Time.unscaledDeltaTime * 3f);
        music.volume = level * currentMix;
        original.volume = level * (1f - currentMix);

        space.volume = voice.volume * settings.voiceSpace;
        if (Time.frameCount == voiceStartFrame) return;

        if (waiting && (waiting != voice.clip ||
            (!voice.isPlaying && waiting.loadState != AudioDataLoadState.Loading))) waiting = null;
        if (!voices.Tick(settings, waiting, space.clip)) waiting = null;
        if (waiting && voice.isPlaying)
        {
            var wet = voices.Lookup(waiting, settings);
            if (wet)
            {
                // 第一次遇到尚未預算的台詞時，讓原聲先播，完成後從相同時間點加入殘響。
                float offset = voice.time;
                waiting = null;
                if (offset < wet.length) PlayTail(wet, offset);
            }
        }
        if (space.clip && !space.isPlaying && !voice.isPlaying) space.clip = null;
    }

    internal void LookAhead(Queue<DialogueLine> lines) => voices.LookAhead(lines);

    public void StopVoice()
    {
        waiting = null;
        if (space)
        {
            space.Stop();
            space.clip = null;
        }
    }

    public void BeginVoice(CannabisAudioSettings settings, AudioClip clip, float volume)
    {
        if (!CannabisVoiceCache.Supported(clip) || settings.voiceSpace <= 0) return;
        voiceStartFrame = Time.frameCount;
        space.volume = volume * settings.voiceSpace;
        var cached = voices.Lookup(clip, settings);
        if (cached) PlayTail(cached, 0);
        else waiting = clip;
    }

    private void PlayTail(AudioClip wet, float offset)
    {
        space.clip = wet;
        space.time = offset;
        space.Play();
    }

    // 將素材響度預先拉近，並為腳步事件預留約 8 dB 的音量空間。
    public AudioClip Step(AudioClip clip, float balance)
    {
        if (!Mathf.Approximately(lastBalance, balance))
        {
            ClearSteps();
            lastBalance = balance;
        }
        if (balance <= 0) return null;
        if (steps.TryGetValue(clip, out var cached)) return cached;
        if (clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.length > 3) return null;
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        if (clip.loadState != AudioDataLoadState.Loaded || clip.samples <= 0) return null;
        float[] data = new float[clip.samples * clip.channels];
        if (!clip.GetData(data, 0)) return null;
        double power = 0;
        foreach (float value in data) power += value * value;
        float gain = Mathf.Clamp(.044f / Mathf.Max(.001f, (float)Math.Sqrt(power / data.Length)), 1f, 12f);
        for (int i = 0; i < data.Length; ++i)
            data[i] = Mathf.Lerp(data[i], CannabisRoom.Limit(data[i] * gain), balance);
        cached = CreateClip("Balanced " + clip.name, data, clip.channels, clip.frequency);
        steps[clip] = cached;
        return cached;
    }

    private static AudioClip CreateClip(string name, float[] data, int channels, int rate)
    {
        var result = AudioClip.Create(name, data.Length / channels, channels, rate, false);
        if (!result || result.SetData(data, 0)) return result;
        Object.Destroy(result);
        return null;
    }

    public void Dispose()
    {
        StopVoice();
        voices.Dispose();
        if (music) { music.Stop(); Object.Destroy(music.gameObject); }
        if (space) Object.Destroy(space.gameObject);
        ClearSteps();
    }

    private void ClearSteps()
    {
        foreach (var clip in steps.Values) if (clip) Object.Destroy(clip);
        steps.Clear();
    }
}
