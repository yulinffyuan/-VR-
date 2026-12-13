using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Schedules brief image or model apparitions for a selected experience mode.</summary>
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
        [Min(0.1f)] public float lifetimeSeconds = 2f;
        [Tooltip("Spawn this cue close to the camera for a brief startling appearance.")]
        public bool closeAppearance;
        public bool faceCamera = true;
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
    [SerializeField] private Vector2 closeDistance = new Vector2(1.2f, 2.4f);

    private readonly List<GameObject> activeAppearances = new List<GameObject>();
    private float nextCueTime;

    private void Start()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        ScheduleNextCue();
    }

    public void SetModeActive(bool active)
    {
        enabled = active;
        if (active)
        {
            ScheduleNextCue();
            return;
        }

        StopAllCoroutines();
        foreach (GameObject appearance in activeAppearances)
            if (appearance != null) Destroy(appearance);
        activeAppearances.Clear();
    }

    private void Update()
    {
        activeAppearances.RemoveAll(item => item == null);
        if (onlyInSelectedMode && PlayerPrefs.GetInt("SelectedDefect", 0) != requiredDefectId)
            return;
        if (Time.timeScale <= 0f || DialogueManager.IsDialogueOpen)
            return;
        if (Time.time < nextCueTime || activeAppearances.Count >= maxConcurrentAppearances)
            return;

        HallucinationCue cue = PickCue();
        if (cue != null && playerCamera != null)
            StartCoroutine(ShowCue(cue));
        ScheduleNextCue();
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

    private IEnumerator ShowCue(HallucinationCue cue)
    {
        float distance = cue.closeAppearance
            ? UnityEngine.Random.Range(closeDistance.x, closeDistance.y)
            : UnityEngine.Random.Range(normalDistance.x, normalDistance.y);
        Vector3 viewport = new Vector3(
            UnityEngine.Random.Range(normalViewportX.x, normalViewportX.y),
            UnityEngine.Random.Range(normalViewportY.x, normalViewportY.y),
            distance);
        Vector3 position = playerCamera.ViewportToWorldPoint(viewport);

        GameObject appearance;
        if (cue.type == CueType.Sprite2D)
        {
            appearance = new GameObject("Hallucination_" + cue.cueName);
            appearance.transform.position = position;
            appearance.transform.rotation = playerCamera.transform.rotation;
            SpriteRenderer spriteRenderer = appearance.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = cue.sprite;
            spriteRenderer.color = Color.white;
            spriteRenderer.sortingOrder = 20;
        }
        else
        {
            Quaternion rotation = cue.faceCamera
                ? Quaternion.LookRotation(playerCamera.transform.position - position, Vector3.up)
                : cue.modelPrefab.transform.rotation;
            appearance = Instantiate(cue.modelPrefab, position, rotation);
            appearance.name = "Hallucination_" + cue.cueName;
        }

        activeAppearances.Add(appearance);
        yield return new WaitForSeconds(cue.lifetimeSeconds);
        if (appearance != null)
        {
            activeAppearances.Remove(appearance);
            Destroy(appearance);
        }
    }

    private void ScheduleNextCue()
    {
        float min = Mathf.Max(1f, Mathf.Min(intervalSeconds.x, intervalSeconds.y));
        float max = Mathf.Max(min, Mathf.Max(intervalSeconds.x, intervalSeconds.y));
        nextCueTime = Time.time + UnityEngine.Random.Range(min, max);
    }
}
