using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 僅模式 13。利用本輪的課桌與既有導引，不改寫桌椅 Prefab 或其他模式的對話事件。
[DisallowMultipleComponent, RequireComponent(typeof(TaskManager)), DefaultExecutionOrder(1150)]
public sealed class HemianopiaTaskController : MonoBehaviour
{
    [Header("同側偏盲（13）｜場景連結")]
    public InteractableObject receptionist;
    public Transform counterGuide, playerRoot, entrance;
    public ClassroomDeskRandomizer classroom;
    public HomonymousHemianopiaController vision;
    public Camera view;
    public TMP_FontAsset taskFont;

    [Header("任務卡與互動提示")]
    public string title, meet, findRoom, findSeat;
    public string counterPrompt, deskPrompt, seatHint;

    [Header("走廊｜世界座標，Y 為圖標高度")]
    public Vector3 corridorGuide = new(-28.5f, 1.4f, -19.6f);
    [Min(.1f)] public float corridorHalfWidth = 2.8f;
    [Min(0)] public float hallwayEntryMargin = 1.5f;
    [Min(.1f)] public float entranceHalfWidth = 2.4f;
    [Min(0)] public float entryDepth = .65f;
    [Min(0)] public float entranceGuideHeight = 1.25f;
    [Tooltip("越過門口中心幾公尺後才觸發第一句獨白。")]
    [Min(.1f)] public float overshootDistance = 4f;
    [Min(0)] public float turnBackDelay = 6f;
    [Tooltip("進入走廊後幾秒仍未進教室，就恢復門口圖標。0 關閉。")]
    [Min(0)] public float roomGuideDelay = 25f;

    [Header("找座位｜進教室後才開始計時，0 關閉該提示")]
    [Min(0)] public float seatReminderDelay = 12f;
    [Min(0)] public float seatGuideDelay = 25f;
    [Tooltip("以入口朝教室中心為正前方，優先挑選缺損側偏離中線至少幾度的課桌。")]
    [Range(0, 60)] public float minimumSideAngle = 15f;
    [Min(0)] public float minimumDoorDistance = 4f;
    [Tooltip("0 隨機，其他值依座標排序後固定抽選。")]
    public int seatSeed;

    [Header("座位牌｜寬度與高度單位為公尺")]
    public string plateText = "我的座位";
    [Min(.1f)] public float plateWidth = .64f;
    [Min(0)] public float plateLift = .04f;
    public Color plateColor = Color.white;
    public Color lettering = new(.06f,.16f,.23f);
    public bool facePlayer = true;

    [Header("對話與配音｜每句可編輯 Content、Voice Clip 和 Anim Trigger")]
    public List<DialogueLine> invitation;
    [Tooltip("再次詢問時播放。留空沿用開場最後一句與配音。")]
    public List<DialogueLine> repeat;
    public List<DialogueLine> missedDoor, turnBack, seatReminder, finish;

    private TaskManager tasks;
    private DefectTaskProfile profile;
    private NPCBehaviorController speaker;
    private Animator clerk;
    private Transform guide, plate;
    private InteractableObject target;
    private readonly List<InteractableObject> desks = new();
    private bool bound, enteredHall, missed, reminded, seatHintShown;
    private float elapsed, pastDoorTime;
    private int Step => tasks.CurrentStepIndex;
    private bool Ready => bound && tasks && DialogueManager.Instance && DialogueManager.CanStartNewDialogue &&
        !PauseMenuManager.IsMenuOpen && Time.timeScale > 0;

    private void Awake()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) != HomonymousHemianopiaController.Mode)
            enabled = false;
    }

    internal DefectTaskProfile CreateProfile()
    {
        if (!receptionist || !playerRoot || !entrance || !classroom || !vision || !view || !taskFont)
        {
            Debug.LogError("同側偏盲任務缺少場景或字型參照。", this);
            enabled = false;
            return null;
        }
        tasks = GetComponent<TaskManager>();
        guide = new GameObject("同側偏盲｜走廊導引").transform;
        guide.SetParent(transform, false);
        guide.position = corridorGuide;
        profile = new DefectTaskProfile
        {
            defectId = HomonymousHemianopiaController.Mode, modeDisplayName = "同側偏盲", taskTitle = title,
            steps = new List<TaskStepData>
            {
                new() { stepDescription = meet, showThroughWallGuide = true,
                    waypointTarget = counterGuide ? counterGuide : receptionist.transform },
                new() { stepDescription = findRoom, showThroughWallGuide = true, waypointTarget = guide },
                new() { stepDescription = findSeat }
            }
        };
        return profile;
    }

    private void Start()
    {
        if (profile == null || !DialogueManager.Instance) { enabled = false; return; }
        clerk = receptionist.GetComponent<Animator>();
        speaker = receptionist.GetComponent<NPCBehaviorController>();
        foreach (var actor in receptionist.GetComponents<NPCBehaviorController>())
            if (actor.enabled && actor.facePlayerDuringDialogue) speaker = actor;

        // 只在此模式替換任務卡、字幕和互動提示的字型。
        var dialog = DialogueManager.Instance;
        if (dialog.dialogueBodyText) dialog.dialogueBodyText.font = taskFont;
        if (dialog.speakerNameText) dialog.speakerNameText.font = taskFont;
        if (dialog.continueHintText) dialog.continueHintText.font = taskFont;
        if (view.TryGetComponent(out GazeInteractor gaze) && gaze.promptActionText)
            gaze.promptActionText.font = taskFont;
        if (tasks.panelCanvasGroup)
            foreach (var label in tasks.panelCanvasGroup.GetComponentsInChildren<TMP_Text>(true))
                label.font = taskFont;

        foreach (Transform child in classroom.transform)
            if (child.TryGetComponent(out InteractableObject desk) && desk.isInteractable)
                desks.Add(desk);
        Bind();
    }

    private void OnEnable()
    {
        if (profile != null && desks.Count > 0) Bind();
    }

    private void Bind()
    {
        bound = true;
        receptionist.RuntimeInteraction = Talk;
        receptionist.SetRuntimePrompt(counterPrompt);
        foreach (var desk in desks) if (desk) desk.SetInteractable(false);
        if (target && Step == 2) EnableSeat();
    }

    private void OnDisable()
    {
        if (!bound) return;
        bound = false;
        if (receptionist && receptionist.RuntimeInteraction == Talk)
        {
            receptionist.RuntimeInteraction = null;
            receptionist.SetRuntimePrompt(null);
        }
        DisableSeat();
        foreach (var desk in desks) if (desk) desk.SetInteractable(true);
    }

    private void Talk(InteractableObject source)
    {
        if (!Ready) return;
        bool first = Step == 0;
        var lines = first ? invitation : repeat;
        if (!first && (lines == null || lines.Count == 0) && invitation != null && invitation.Count > 0)
            lines = new List<DialogueLine> { invitation[invitation.Count - 1] };

        DialogueManager.Instance.StartDialogue(lines, () =>
        {
            if (!this || !bound) return;
            Idle();
            if (first) tasks.CompleteHemianopiaStep(0);
        }, line => { if (string.IsNullOrEmpty(line.animTrigger)) Idle(); }, speaker);
    }

    private void Idle()
    {
        int idle = Animator.StringToHash("Base Layer.Idle");
        if (clerk && clerk.isActiveAndEnabled && clerk.HasState(0, idle))
            clerk.CrossFadeInFixedTime(idle, .12f);
    }

    private void Update()
    {
        if (!Ready) return;
        if (Step == 1) CheckRoute();
        else if (Step == 2)
        {
            elapsed += Time.deltaTime;
            if (seatGuideDelay > 0 && elapsed >= seatGuideDelay)
                profile.steps[2].showThroughWallGuide = true;
            else if (!seatHintShown && seatReminderDelay > 0 && elapsed >= seatReminderDelay)
            {
                seatHintShown = true;
                DialogueManager.Instance.StartDialogue(seatReminder);
            }
        }
    }

    private void CheckRoute()
    {
        var p = playerRoot.position;
        var local = classroom.transform.InverseTransformPoint(p);
        var door = entrance.InverseTransformPoint(p);
        // 只看平面座標。必須跨過門檻或已在課桌區，不因貼著外牆走動而跳步。
        bool inside = Mathf.Abs(local.x) <= classroom.roomAreaSize.x * .5f &&
                      Mathf.Abs(local.z) <= classroom.roomAreaSize.y * .5f;
        if (inside || (Mathf.Abs(door.x) <= entranceHalfWidth && -door.z >= entryDepth &&
                       -door.z <= classroom.roomAreaSize.y + entryDepth))
        {
            BeginSearch();
            return;
        }

        bool inHall = Mathf.Abs(p.z - corridorGuide.z) <= corridorHalfWidth &&
                      p.x <= corridorGuide.x + hallwayEntryMargin;
        if (!enteredHall)
        {
            guide.position = corridorGuide;
            if (!inHall) return;
            enteredHall = true;
            profile.steps[1].showThroughWallGuide = false;
        }
        elapsed += Time.deltaTime;
        if (roomGuideDelay > 0 && elapsed >= roomGuideDelay)
        {
            guide.position = entrance.position + Vector3.up * entranceGuideHeight;
            profile.steps[1].showThroughWallGuide = true;
            return;
        }

        if (!inHall || door.x > -overshootDistance)
        {
            pastDoorTime = 0;
            return;
        }
        if (!missed)
        {
            missed = true;
            DialogueManager.Instance.StartDialogue(missedDoor);
        }
        else if (!reminded && (pastDoorTime += Time.deltaTime) >= turnBackDelay)
        {
            reminded = true;
            DialogueManager.Instance.StartDialogue(turnBack);
        }
    }

    private void BeginSearch()
    {
        if (!ChooseSeat(out var top))
        {
            Debug.LogError("同側偏盲任務找不到可互動課桌，請確認 Classroom_Zone 的 Prefab。", this);
            enabled = false;
            return;
        }
        MakePlate(top);
        elapsed = 0;
        profile.taskHint = seatHint;
        profile.steps[2].waypointTarget = plate;
        tasks.CompleteHemianopiaStep(1);
        EnableSeat();
    }

    private void EnableSeat()
    {
        plate.gameObject.SetActive(true);
        target.SetRuntimePrompt(deskPrompt);
        target.RuntimeInteraction = Confirm;
        target.SetInteractable(true);
    }

    private void DisableSeat()
    {
        if (plate) plate.gameObject.SetActive(false);
        if (!target || target.RuntimeInteraction != Confirm) return;
        target.RuntimeInteraction = null;
        target.SetRuntimePrompt(null);
        target.SetInteractable(false);
    }

    private void Confirm(InteractableObject desk)
    {
        if (!Ready || desk != target || Step != 2) return;
        DialogueManager.Instance.StartDialogue(finish, () =>
        {
            if (!this || !bound || Step != 2) return;
            DisableSeat();
            profile.taskHint = "";
            tasks.CompleteHemianopiaStep(2);
        });
    }

    // 入口在教室角落。以走向教室中心的斜向動線判定左右，不用單純的世界 X。
    private bool ChooseSeat(out Vector3 top)
    {
        Vector3 origin = entrance.position;
        var forward = Vector3.ProjectOnPlane(classroom.transform.position - origin, Vector3.up).normalized;
        var blind = Vector3.Cross(Vector3.up, forward);
        if (vision.defectSide == HomonymousHemianopiaController.FieldSide.Left) blind = -blind;
        float threshold = Mathf.Sin(minimumSideAngle * Mathf.Deg2Rad);
        var pool = new List<(InteractableObject desk, Vector3 position)>();
        int best = -1;
        Physics.SyncTransforms();

        void Consider(GameObject item)
        {
            if (!item || !item.activeInHierarchy || !item.TryGetComponent(out InteractableObject desk) ||
                !desks.Contains(desk)) return;
            var table = item.transform.Find("Table08");
            var parts = (table ? table : item.transform).GetComponentsInChildren<Renderer>();
            if (parts.Length == 0) return;
            var bounds = parts[0].bounds;
            foreach (var r in parts) bounds.Encapsulate(r.bounds);
            var pos = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            Vector3 delta = Vector3.ProjectOnPlane(pos - origin, Vector3.up);
            float side = Vector3.Dot(blind, delta.normalized);
            Vector3 label = pos + Vector3.up * (plateLift + plateWidth * .2f);
            bool visible = !Physics.Linecast(origin + Vector3.up * 1.4f, label, out var obstruction,
                               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                           obstruction.transform.IsChildOf(item.transform) ||
                           obstruction.transform.IsChildOf(playerRoot);
            // 先挑入口可見的盲側桌，配置改變時保留可完成的候選桌。
            int rank = (visible ? 8 : 0) + (side > 0 ? 4 : 0) + (side >= threshold ? 2 : 0)
                       + (delta.magnitude >= minimumDoorDistance ? 1 : 0);
            if (rank < best) return;
            if (rank > best) pool.Clear();
            best = rank;
            pool.Add((desk, pos));
        }

        foreach (var item in classroom.DistractorDesks) Consider(item);
        Consider(classroom.TargetDesk);
        top = default;
        if (pool.Count == 0) return false;
        pool.Sort((a, b) => a.position.z == b.position.z ? a.position.x.CompareTo(b.position.x) :
            a.position.z.CompareTo(b.position.z));
        int pick = (seatSeed == 0 ? new System.Random() : new System.Random(seatSeed)).Next(pool.Count);
        (target, top) = pool[pick];
        return true;
    }

    private void MakePlate(Vector3 top)
    {
        // 這是場景中的實體標示，會被牆面與偏盲效果遮住。互動沿用桌子的碰撞層。
        var board = new GameObject("同側偏盲｜座位牌", typeof(RectTransform), typeof(Canvas), typeof(Image));
        board.layer = target.gameObject.layer;
        board.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)board.transform;
        rect.sizeDelta = new Vector2(500, 200);
        rect.localScale = Vector3.one * (plateWidth / 500);
        rect.position = top + Vector3.up * (plateLift + plateWidth * .2f);
        rect.SetParent(target.transform, true);
        var image = board.GetComponent<Image>();
        image.color = plateColor;
        image.raycastTarget = false;
        board.AddComponent<BoxCollider>().size = new Vector3(500, 200, 12);
        var textObject = new GameObject("座位文字", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.layer = board.layer;
        textObject.transform.SetParent(rect, false);
        var label = textObject.GetComponent<TextMeshProUGUI>();
        label.rectTransform.sizeDelta = new Vector2(466, 174);
        label.font = taskFont;
        label.color = lettering;
        label.text = plateText;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 18;
        label.fontSizeMax = 100;
        label.raycastTarget = false;
        plate = rect;
        TurnPlate(entrance.position);
    }

    private void TurnPlate(Vector3 observer)
    {
        Vector3 forward = Vector3.ProjectOnPlane(plate.position - observer, Vector3.up);
        if (forward.sqrMagnitude > .001f) plate.rotation = Quaternion.LookRotation(forward);
    }

    private void LateUpdate()
    {
        if (facePlayer && plate && plate.gameObject.activeSelf && view) TurnPlate(view.transform.position);
    }
}
