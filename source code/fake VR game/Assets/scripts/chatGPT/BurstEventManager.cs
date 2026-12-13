using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Plays timed instruction dialogue and monitors the active rule window.</summary>
public class BurstEventManager : MonoBehaviour
{
    [Serializable]
    public class BurstEvent
    {
        public string eventName = "Burst event";
        public string ruleId = "avoid_floor_zone";
        public List<DialogueLine> dialogueLines = new List<DialogueLine>();
        [Min(1f)] public float ruleDurationSeconds = 20f;
    }

    [Header("Mode and timing")]
    [SerializeField] private int requiredDefectId = 10;
    [SerializeField] private bool onlyInSelectedMode = true;
    [SerializeField] private Vector2 firstEventDelay = new Vector2(25f, 45f);
    [SerializeField] private Vector2 repeatEventDelay = new Vector2(35f, 60f);
    [SerializeField] private bool repeatEvents = true;
    [SerializeField] private List<BurstEvent> events = new List<BurstEvent>();

    [Header("Player and outcome")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private string defectSelectionSceneName = "DefectSelectScene";
    [SerializeField] private List<AudioClip> failureAudioClips = new List<AudioClip>();
    [SerializeField, Min(0f)] private float blackoutLeadInSeconds = 0.35f;
    [SerializeField, Min(0f)] private float silentReturnDelaySeconds = 1.5f;
    [SerializeField] private UnityEvent onRuleSurvived;
    [SerializeField] private UnityEvent onRuleViolation;

    private float timer;
    private float ruleTimeRemaining;
    private string activeRuleId;
    private bool ruleActive;
    private bool failed;
    private bool failureSequenceRunning;
    private bool waitingForDialogue;
    private int previousEventIndex = -1;
    private int previousFailureClipIndex = -1;
    private GameObject failureBlackoutCanvas;
    private AudioSource failureAudioSource;

    public bool IsRuleActive => ruleActive;
    public bool HasFailed => failed;
    public string ActiveRuleId => activeRuleId;

    private void Start()
    {
        ScheduleNextEvent(firstEventDelay);
    }

    public void SetModeActive(bool active)
    {
        enabled = active;
        if (active)
        {
            ResetEventSequence();
            return;
        }

        ruleActive = false;
        waitingForDialogue = false;
        activeRuleId = null;
        if (failureAudioSource != null) failureAudioSource.Stop();
        if (failureBlackoutCanvas != null) Destroy(failureBlackoutCanvas);
        failureBlackoutCanvas = null;
        failureSequenceRunning = false;
    }

    private void Update()
    {
        if (failed || (onlyInSelectedMode && PlayerPrefs.GetInt("SelectedDefect", 0) != requiredDefectId))
            return;
        if (Time.timeScale <= 0f || DialogueManager.IsDialogueOpen || waitingForDialogue)
            return;

        if (ruleActive)
        {
            ruleTimeRemaining -= Time.deltaTime;
            if (ruleTimeRemaining <= 0f) CompleteRule();
            return;
        }

        timer -= Time.deltaTime;
        if (timer <= 0f) BeginNextEvent();
    }

    private void BeginNextEvent()
    {
        DialogueManager dialogueManager = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindFirstObjectByType<DialogueManager>();
        int eventIndex = PickEventIndex();

        if (dialogueManager == null || eventIndex < 0 || !DialogueManager.CanStartNewDialogue)
        {
            timer = 1f;
            return;
        }

        BurstEvent burstEvent = events[eventIndex];
        if (burstEvent.dialogueLines == null || burstEvent.dialogueLines.Count == 0)
        {
            Debug.LogWarning($"[BurstEventManager] {burstEvent.eventName} has no dialogue lines.", this);
            ScheduleNextEvent(repeatEventDelay);
            return;
        }

        previousEventIndex = eventIndex;
        waitingForDialogue = true;
        dialogueManager.StartDialogue(burstEvent.dialogueLines, onComplete: () =>
        {
            waitingForDialogue = false;
            if (failed) return;
            activeRuleId = burstEvent.ruleId;
            ruleTimeRemaining = Mathf.Max(1f, burstEvent.ruleDurationSeconds);
            ruleActive = true;
        });
    }

    private int PickEventIndex()
    {
        if (events == null || events.Count == 0) return -1;
        if (events.Count == 1) return 0;
        int index = UnityEngine.Random.Range(0, events.Count);
        if (index == previousEventIndex) index = (index + 1) % events.Count;
        return index;
    }

    private void ScheduleNextEvent(Vector2 range)
    {
        float min = Mathf.Max(1f, Mathf.Min(range.x, range.y));
        float max = Mathf.Max(min, Mathf.Max(range.x, range.y));
        timer = UnityEngine.Random.Range(min, max);
    }

    public void NotifyForbiddenContact(string ruleId, GameObject entrant)
    {
        if (!ruleActive || failed || ruleId != activeRuleId || !IsPlayer(entrant)) return;
        failed = true;
        ruleActive = false;
        ShowBlackout();
        onRuleViolation?.Invoke();
        if (!failureSequenceRunning) StartCoroutine(FailureSequence());
        Debug.Log($"[BurstEventManager] Rule '{ruleId}' was violated.", this);
    }

    private IEnumerator FailureSequence()
    {
        failureSequenceRunning = true;
        yield return new WaitForSecondsRealtime(blackoutLeadInSeconds);

        AudioClip clip = PickFailureClip();
        if (clip != null)
        {
            if (failureAudioSource == null)
            {
                GameObject audioObject = new GameObject("BurstFailureAudio");
                audioObject.transform.SetParent(transform, false);
                failureAudioSource = audioObject.AddComponent<AudioSource>();
                failureAudioSource.playOnAwake = false;
                failureAudioSource.spatialBlend = 0f;
            }

            failureAudioSource.PlayOneShot(clip);
            float playbackDuration = clip.length / Mathf.Max(0.01f, Mathf.Abs(failureAudioSource.pitch));
            yield return new WaitForSecondsRealtime(playbackDuration);
        }
        else
        {
            Debug.LogWarning("[BurstEventManager] No failure audio clips are assigned; using the silent return delay.", this);
            yield return new WaitForSecondsRealtime(silentReturnDelaySeconds);
        }

        if (Application.CanStreamedLevelBeLoaded(defectSelectionSceneName))
        {
            SceneManager.LoadScene(defectSelectionSceneName);
        }
        else
        {
            Debug.LogError($"[BurstEventManager] Cannot load scene '{defectSelectionSceneName}'. Add it to Build Settings / Build Profiles.", this);
        }
    }

    private AudioClip PickFailureClip()
    {
        if (failureAudioClips == null || failureAudioClips.Count == 0) return null;

        List<int> validIndices = new List<int>();
        for (int i = 0; i < failureAudioClips.Count; i++)
            if (failureAudioClips[i] != null) validIndices.Add(i);
        if (validIndices.Count == 0) return null;

        int selected = UnityEngine.Random.Range(0, validIndices.Count);
        if (validIndices.Count > 1 && validIndices[selected] == previousFailureClipIndex)
            selected = (selected + 1) % validIndices.Count;
        previousFailureClipIndex = validIndices[selected];
        return failureAudioClips[previousFailureClipIndex];
    }

    private void ShowBlackout()
    {
        if (failureBlackoutCanvas != null) return;

        failureBlackoutCanvas = new GameObject("BurstFailureBlackout", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = failureBlackoutCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;

        CanvasScaler scaler = failureBlackoutCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        GameObject blackImageObject = new GameObject("BlackScreen", typeof(RectTransform), typeof(Image));
        blackImageObject.transform.SetParent(failureBlackoutCanvas.transform, false);
        RectTransform rect = blackImageObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = blackImageObject.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = true;
    }

    private bool IsPlayer(GameObject entrant)
    {
        if (entrant == null) return false;
        if (playerRoot != null)
            return entrant.transform == playerRoot || entrant.transform.IsChildOf(playerRoot);
        return entrant.CompareTag("Player");
    }

    private void CompleteRule()
    {
        ruleActive = false;
        activeRuleId = null;
        onRuleSurvived?.Invoke();
        if (repeatEvents) ScheduleNextEvent(repeatEventDelay);
        else timer = float.PositiveInfinity;
    }

    public void ResetEventSequence()
    {
        StopAllCoroutines();
        failed = false;
        ruleActive = false;
        waitingForDialogue = false;
        activeRuleId = null;
        failureSequenceRunning = false;
        if (failureAudioSource != null) failureAudioSource.Stop();
        if (failureBlackoutCanvas != null) Destroy(failureBlackoutCanvas);
        failureBlackoutCanvas = null;
        ScheduleNextEvent(firstEventDelay);
    }
}
