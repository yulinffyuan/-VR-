using UnityEngine;

/// <summary>Reuses the project's whisper clips as spatialized, intermittent audio cues.</summary>
[DisallowMultipleComponent]
public class PsychosisWhisperDirector : MonoBehaviour
{
    [SerializeField] private int requiredDefectId = 10;
    [SerializeField] private Transform playerListener;
    [SerializeField] private PerceptualAudioManager sourceAudioManager;
    [SerializeField] private Vector2 intervalSeconds = new Vector2(22f, 38f);
    [SerializeField] private Vector2 distanceRange = new Vector2(1.5f, 5f);
    [SerializeField] private float heightOffset = 0.15f;
    [SerializeField, Range(0f, 1f)] private float volume = 0.42f;
    [SerializeField] private float spatialBlend = 1f;
    [SerializeField] private float minDistance = 0.35f;
    [SerializeField] private float maxDistance = 8f;

    private AudioSource source;
    private float nextWhisperTime;
    private int previousClipIndex = -1;

    private void Start()
    {
        if (playerListener == null && Camera.main != null) playerListener = Camera.main.transform;
        if (sourceAudioManager == null) sourceAudioManager = FindFirstObjectByType<PerceptualAudioManager>();
        GameObject audioObject = new GameObject("PsychosisSpatialWhisper");
        audioObject.transform.SetParent(transform, false);
        source = audioObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = spatialBlend;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = minDistance;
        source.maxDistance = Mathf.Max(minDistance + 0.1f, maxDistance);
        ScheduleNext();
    }

    public void SetModeActive(bool active)
    {
        enabled = active;
        if (active)
            ScheduleNext();
        else if (source != null)
            source.Stop();
    }

    private void Update()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) != requiredDefectId ||
            Time.timeScale <= 0f || DialogueManager.IsDialogueOpen ||
            sourceAudioManager == null || playerListener == null || source == null)
            return;

        AudioClip[] clips = sourceAudioManager.paranoidWhisperClips;
        if (clips == null || clips.Length == 0 || Time.time < nextWhisperTime || source.isPlaying)
            return;

        int index = Random.Range(0, clips.Length);
        if (clips.Length > 1 && index == previousClipIndex) index = (index + 1) % clips.Length;
        previousClipIndex = index;
        AudioClip clip = clips[index];
        if (clip == null)
        {
            ScheduleNext();
            return;
        }

        Vector3 direction = Random.onUnitSphere;
        if (direction.y < -0.35f) direction.y = Mathf.Abs(direction.y);
        direction.Normalize();
        float distance = Random.Range(distanceRange.x, distanceRange.y);
        source.transform.position = playerListener.position + direction * distance + Vector3.up * heightOffset;
        source.pitch = Random.Range(0.92f, 1.06f);
        source.PlayOneShot(clip, volume);
        ScheduleNext();
    }

    private void ScheduleNext()
    {
        float min = Mathf.Max(1f, Mathf.Min(intervalSeconds.x, intervalSeconds.y));
        float max = Mathf.Max(min, Mathf.Max(intervalSeconds.x, intervalSeconds.y));
        nextWhisperTime = Time.time + Random.Range(min, max);
    }

    private void OnDisable()
    {
        if (source != null) source.Stop();
    }
}
