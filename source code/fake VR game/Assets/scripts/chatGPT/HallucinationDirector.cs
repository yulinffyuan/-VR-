using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Schedules brief image or model apparitions for a selected experience mode.</summary>
[DefaultExecutionOrder(150)] // 等玩家移動與左右眼位置同步後再定位。
public class HallucinationDirector : MonoBehaviour
{
    public enum CueType { Sprite2D, Model3D }

    [Serializable]
    public class HallucinationCue
    {
        public string cueName = "Apparition";
        public CueType type = CueType.Sprite2D;
        public Sprite sprite;
        public GameObject modelPrefab;
        [Min(0f)] public float selectionWeight = 1f;
        [Tooltip("本體可見秒數。驚嚇包含現身、撲近與停留，不含殘影。")]
        [Min(0.1f)] public float lifetimeSeconds = 2f;
        [Tooltip("先在正前方現身，再躍向玩家並留下殘影。")]
        public bool closeAppearance;
        [Tooltip("持續轉向玩家。貼圖正面為 -Z，模型正面為 +Z。")]
        public bool faceCamera = true;
        [Tooltip("對準視線的位置，相對於物件原點，以縮放後的公尺計算。例如腳底為原點的模型，Y 可填入臉部高度。")]
        public Vector3 focusOffset;
        [Tooltip("模型正面若朝 -Z，填 180。")]
        public float facingYawOffset;

        [Header("幻覺音效（可留空）")]
        [Tooltip("幻覺實際出現時播放。")]
        public AudioClip appearClip;
        [Tooltip("勾選 Close Appearance 時，撲到眼前的瞬間播放一次。")]
        public AudioClip jumpScareClip;
        [Tooltip("本體自然消失時播放，不等殘影淡出。對話或切換模式中斷時不播放。")]
        public AudioClip disappearClip;
        [Tooltip("這個幻覺的三種音效共用此音量，仍受遊戲總音量控制。")]
        [Range(0f, 1f)] public float audioVolume = 0.65f;
    }

    [Header("Mode gate")]
    [SerializeField] private int requiredDefectId = 10;
    [SerializeField] private bool onlyInSelectedMode = true;
    [SerializeField] private Camera playerCamera;

    [Header("Scheduling")]
    [SerializeField] private Vector2 intervalSeconds = new Vector2(18f, 32f);
    [SerializeField, Min(1)] private int maxConcurrentAppearances = 1;
    [SerializeField] private List<HallucinationCue> cues = new List<HallucinationCue>();
    [SerializeField] private Vector2 normalViewportX = new Vector2(0.18f, 0.82f);
    [SerializeField] private Vector2 normalViewportY = new Vector2(0.16f, 0.84f);
    [SerializeField] private Vector2 normalDistance = new Vector2(5f, 12f);
    [Header("Jump scare")]
    [SerializeField, Min(0.5f)] private float jumpStartDistance = 4.5f;
    [Tooltip("撲近後焦點與玩家眼睛的距離範圍（公尺）。")]
    [SerializeField] private Vector2 closeDistance = new Vector2(0.48f, 0.54f);
    [SerializeField, Min(0f)] private float jumpHeight = 0.22f;
    [SerializeField, Min(0f)] private float afterimageSeconds = 0.85f;
    [SerializeField, Range(0f, 1f)] private float afterimageStrength = 0.75f;
    [SerializeField] private Shader afterimageShader;

    private sealed class Appearance
    {
        public HallucinationCue cue;
        public GameObject body;
        public float startTime, startDistance, endDistance;
        public bool impacted;
        public Vector3 Focus => body.transform.position + body.transform.rotation * cue.focusOffset;
        public HallucinationAfterimage echo;
    }

    private readonly List<Appearance> activeAppearances = new List<Appearance>();
    private readonly List<(AudioSource source, Appearance owner)> cueSounds = new List<(AudioSource, Appearance)>();
    private bool audioPaused;
    private float nextCueTime;

    private void OnEnable()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        ScheduleNextCue();
    }

    public void SetModeActive(bool active)
    {
        enabled = active;
    }

    private void OnDisable() => ClearAppearances();

    private void ClearAppearances()
    {
        for (int i = activeAppearances.Count - 1; i >= 0; i--) RemoveAppearance(i);
        foreach (var sound in cueSounds)
        {
            if (sound.source == null) continue;
            sound.source.Stop();
            Destroy(sound.source.gameObject);
        }
        cueSounds.Clear();
        audioPaused = false;
    }

    private void RemoveAppearance(int index)
    {
        Appearance current = activeAppearances[index];
        current.echo?.Dispose();
        if (current.body != null) Destroy(current.body);
        activeAppearances.RemoveAt(index);
    }

    private bool InMode => !onlyInSelectedMode || PlayerPrefs.GetInt("SelectedDefect", 0) == requiredDefectId;

    private void LateUpdate()
    {
        if (!InMode || DialogueManager.IsDialogueOpen)
        {
            ClearAppearances();
            return;
        }
        bool paused = Time.timeScale <= 0f;
        if (paused != audioPaused)
        {
            audioPaused = paused;
            foreach (var sound in cueSounds)
            {
                if (sound.source == null) continue;
                if (paused) sound.source.Pause();
                else sound.source.UnPause();
            }
        }
        if (paused) return;
        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera == null)
        {
            ClearAppearances();
            return;
        }

        if (Time.time >= nextCueTime && activeAppearances.Count < maxConcurrentAppearances)
        {
            HallucinationCue cue = PickCue();
            if (cue != null) ShowCue(cue);
            ScheduleNextCue();
        }
        for (int i = activeAppearances.Count - 1; i >= 0; i--)
            if (!UpdateAppearance(activeAppearances[i])) RemoveAppearance(i);
        UpdateCueSounds();
    }

    private void PlayCueSound(Appearance owner, AudioClip clip)
    {
        if (clip == null || owner.cue.audioVolume <= 0f) return;

        // 音源獨立於本體，撲近時跟隨焦點，本體隱藏或銷毀後仍可播完尾音。
        var obj = new GameObject("HallucinationAudio_" + owner.cue.cueName);
        obj.transform.SetParent(transform, false);
        obj.transform.position = owner.Focus;
        var source = obj.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = 24f;
        source.volume = owner.cue.audioVolume;
        source.clip = clip;
        source.Play();
        cueSounds.Add((source, owner));
    }

    private void UpdateCueSounds()
    {
        for (int i = cueSounds.Count - 1; i >= 0; i--)
        {
            var (source, owner) = cueSounds[i];
            if (source == null || (!source.isPlaying && source.clip.loadState != AudioDataLoadState.Loading))
            {
                if (source != null) Destroy(source.gameObject);
                cueSounds.RemoveAt(i);
                continue;
            }
            if (owner.body != null && owner.body.activeSelf) source.transform.position = owner.Focus;
        }
    }

    private HallucinationCue PickCue()
    {
        float totalWeight = 0f;
        foreach (HallucinationCue cue in cues)
            if (cue != null && cue.selectionWeight > 0f && IsCueUsable(cue)) totalWeight += cue.selectionWeight;
        if (totalWeight <= 0f) return null;

        float choice = UnityEngine.Random.value * totalWeight;
        foreach (HallucinationCue cue in cues)
        {
            if (cue == null || cue.selectionWeight <= 0f || !IsCueUsable(cue)) continue;
            choice -= cue.selectionWeight;
            if (choice <= 0f) return cue;
        }
        return null;
    }

    private static bool IsCueUsable(HallucinationCue cue)
    {
        return cue.type == CueType.Sprite2D ? cue.sprite != null : cue.modelPrefab != null;
    }

    private Camera RightEye
    {
        get
        {
            GameModeManager manager = GameModeManager.Instance;
            return manager != null && manager.mainCamera == playerCamera ? manager.RightEyeCamera : null;
        }
    }

    private Vector3 EyeCenter
    {
        get
        {
            Camera right = RightEye;
            Vector3 left = playerCamera.transform.position;
            return right == null ? left : (left + right.transform.position) * 0.5f;
        }
    }

    private void ShowCue(HallucinationCue cue)
    {
        var current = new Appearance { cue = cue, startTime = Time.time };
        Transform view = playerCamera.transform;
        Vector3 focus;
        if (cue.closeAppearance)
        {
            float minimum = Mathf.Max(playerCamera.nearClipPlane + 0.18f, RightEye != null ? 0.65f : 0.3f);
            current.endDistance = Mathf.Max(minimum, UnityEngine.Random.Range(closeDistance.x, closeDistance.y));
            current.startDistance = Mathf.Max(current.endDistance + 0.5f, jumpStartDistance);
            // 牆面很近時縮短助跑距離，避免整段動作都藏在牆後。
            if (Physics.Raycast(EyeCenter, view.forward, out RaycastHit hit, current.startDistance + 0.3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                current.startDistance = Mathf.Min(current.startDistance, hit.distance - 0.3f);
                if (current.startDistance <= current.endDistance + 0.25f) return;
            }
            focus = EyeCenter + view.forward * current.startDistance;
        }
        else
        {
            focus = playerCamera.ViewportToWorldPoint(new Vector3(
                UnityEngine.Random.Range(normalViewportX.x, normalViewportX.y),
                UnityEngine.Random.Range(normalViewportY.x, normalViewportY.y),
                UnityEngine.Random.Range(normalDistance.x, normalDistance.y))) + (EyeCenter - view.position);
        }

        Quaternion rotation = cue.type == CueType.Sprite2D ? view.rotation : cue.modelPrefab.transform.rotation;
        if (cue.faceCamera) rotation = FacingRotation(cue, focus, rotation);
        Vector3 position = focus - rotation * cue.focusOffset;
        if (cue.type == CueType.Sprite2D)
        {
            current.body = new GameObject();
            current.body.transform.SetPositionAndRotation(position, rotation);
            SpriteRenderer spriteRenderer = current.body.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = cue.sprite;
            spriteRenderer.sortingOrder = 20;
        }
        else
        {
            current.body = Instantiate(cue.modelPrefab, position, rotation);
        }
        current.body.name = "Hallucination_" + cue.cueName;
        activeAppearances.Add(current);
        PlayCueSound(current, cue.appearClip);
    }

    private Quaternion FacingRotation(HallucinationCue cue, Vector3 focus, Quaternion fallback)
    {
        Vector3 towardPlayer = EyeCenter - focus;
        if (towardPlayer.sqrMagnitude < 0.000001f) return fallback;
        Vector3 up = cue.closeAppearance ? playerCamera.transform.up : Vector3.up;
        if (cue.type == CueType.Sprite2D) towardPlayer = -towardPlayer;
        return Quaternion.LookRotation(towardPlayer, up) * Quaternion.Euler(0f, cue.facingYawOffset, 0f);
    }

    private bool UpdateAppearance(Appearance current)
    {
        HallucinationCue cue = current.cue;
        float elapsed = Time.time - current.startTime;
        float duration = Mathf.Max(0.1f, cue.lifetimeSeconds);
        if (current.body == null) return false;
        Transform body = current.body.transform;
        if (!cue.closeAppearance)
        {
            if (elapsed >= duration)
            {
                PlayCueSound(current, cue.disappearClip);
                return false;
            }
            if (cue.faceCamera)
            {
                Vector3 focus = current.Focus;
                Quaternion rotation = FacingRotation(cue, focus, body.rotation);
                body.SetPositionAndRotation(focus - rotation * cue.focusOffset, rotation);
            }
            return true;
        }

        // 前 28% 現身，中段沿拋物線撲近，最後 26% 停在眼前。
        // 用倒數深度內插，讓最後幾幀仍看得出逐漸放大的臉。
        Transform view = playerCamera.transform;
        float jump = Mathf.InverseLerp(0.28f, 0.74f, elapsed / duration);
        if (current.body.activeSelf)
        {
            float progress = Mathf.SmoothStep(0f, 1f, jump * jump);
            float distance = 1f / Mathf.Lerp(1f / current.startDistance, 1f / current.endDistance, progress);
            Vector3 target = EyeCenter + view.forward * distance + view.up * (4f * jumpHeight * jump * (1f - jump));
            Quaternion rotation = cue.faceCamera ? FacingRotation(cue, target, body.rotation) : body.rotation;
            body.SetPositionAndRotation(target - rotation * cue.focusOffset, rotation);

            if (jump >= 1f && !current.impacted)
            {
                current.impacted = true;
                PlayCueSound(current, cue.jumpScareClip);
                if (afterimageStrength > 0f && afterimageSeconds > 0f && afterimageShader != null)
                    current.echo = new HallucinationAfterimage(current.body, afterimageShader, playerCamera, EyeCenter);
            }
            if (elapsed >= duration)
            {
                PlayCueSound(current, cue.disappearClip);
                current.body.SetActive(false);
            }
        }

        if (current.echo == null) return elapsed < duration;
        float fade = Mathf.Clamp01((elapsed - duration) / Mathf.Max(0.001f, afterimageSeconds));
        if (fade >= 1f) return false;
        float strength = afterimageStrength * (1f - fade) * (1f - fade * fade);
        current.echo.Draw(EyeCenter, view.rotation, current.endDistance, fade, strength, elapsed < duration);
        return true;
    }

#if UNITY_EDITOR
    [ContextMenu("測試撲近驚嚇（播放模式）")]
    private void PreviewJumpScare()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || !InMode || playerCamera == null ||
            Time.timeScale <= 0f || DialogueManager.IsDialogueOpen || activeAppearances.Count >= maxConcurrentAppearances)
            return;
        HallucinationCue cue = cues.Find(item => item != null && item.closeAppearance && IsCueUsable(item));
        if (cue == null) return;
        ShowCue(cue);
        ScheduleNextCue();
    }
#endif

    private void ScheduleNextCue()
    {
        float min = Mathf.Max(1f, Mathf.Min(intervalSeconds.x, intervalSeconds.y));
        float max = Mathf.Max(min, Mathf.Max(intervalSeconds.x, intervalSeconds.y));
        nextCueTime = Time.time + UnityEngine.Random.Range(min, max);
    }
}
