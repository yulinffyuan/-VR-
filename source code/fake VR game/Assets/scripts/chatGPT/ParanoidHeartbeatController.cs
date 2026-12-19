using UnityEngine;
using Settings = ParanoidDialogueDatabase.Heartbeat;

// 一拍播放一個完整的雙音，變更間隔而不改音高。聲音和畫面共用同一個節拍。
public sealed class ParanoidHeartbeatController : MonoBehaviour
{
    private Settings settings;
    private AudioSource channel;
    private float phase, sinceBeat = 10, holdUntil, peak;
    private bool paused;
    public float Intensity { get; private set; }
    public float Bpm { get; private set; }
    public float Vignette => Mathf.Clamp01(settings.vignette + Intensity *
        (settings.darken + settings.pulse * Mathf.Exp(-sinceBeat * 12)));

    internal void Initialize(Settings values, VisualEffectManager effects)
    {
        settings = values;
        channel = gameObject.AddComponent<AudioSource>();
        channel.playOnAwake = false;
        channel.spatialBlend = 0;
        if (effects) effects.GroupHeartbeat = this;
    }

    internal void Tick(float distance, float factor, bool finished)
    {
        bool freeze = PauseMenuManager.IsMenuOpen || Time.timeScale <= 0;
        if (paused != freeze)
        {
            paused = freeze;
            if (freeze) channel.Pause();
            else channel.UnPause();
        }
        if (paused) return;

        float dt = Time.deltaTime;
        float near = settings.near;
        float proximity = Mathf.InverseLerp(Mathf.Max(near + .1f, settings.far), near, distance);
        float target = Mathf.Clamp01(proximity * factor);
        if (target >= peak || finished)
        {
            peak = target;
            holdUntil = Time.time + settings.linger;
        }
        // 只在離開時短暫保留當下的節奏，每幀繼續往外走不會延長倒數。
        else if (Time.time >= holdUntil) peak = target;
        else peak = Mathf.Min(peak, Intensity);
        float duration = peak > Intensity ? settings.rise : settings.fall;
        Intensity = Mathf.MoveTowards(Intensity, peak, dt / Mathf.Max(.05f, duration));
        if (PerceptualAudioManager.Instance) PerceptualAudioManager.Instance.GroupTension = Intensity;
        Bpm = Mathf.Lerp(settings.minBpm, Mathf.Max(settings.minBpm, settings.maxBpm), Intensity);
        channel.volume = settings.volume * Intensity;
        sinceBeat += dt;
        if (Intensity <= .001f)
        {
            phase = 1;
            if (channel.isPlaying) channel.Stop();
            return;
        }
        phase += dt * Bpm / 60f;
        if (phase < 1) return;
        phase %= 1;
        sinceBeat = 0;
        if (settings.clip) channel.PlayOneShot(settings.clip);
    }

    private void OnDisable()
    {
        if (channel) channel.Stop();
        if (PerceptualAudioManager.Instance) PerceptualAudioManager.Instance.GroupTension = 0;
    }
}
