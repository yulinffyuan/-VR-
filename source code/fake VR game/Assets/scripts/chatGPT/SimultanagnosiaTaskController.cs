using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// 模式 12 的場景物件和問卷只在遊玩期間建立，其他模式沿用原有課桌和對話。
[DisallowMultipleComponent, RequireComponent(typeof(TaskManager)), DefaultExecutionOrder(1150)]
public sealed class SimultanagnosiaTaskController : MonoBehaviour
{
    [Header("場景連結｜同時失認症（12）")]
    public InteractableObject receptionist;
    public ClassroomDeskRandomizer classroom;
    public Transform entrance;
    public Transform counterGuide;
    public SimultanagnosiaController vision;
    public TMP_FontAsset surveyFont;
    [Header("任務卡、互動與到達教室的範圍")]
    public string title, meet, inspect, deliver, delivered;
    [TextArea] public string seatHint;
    public string counterPrompt, exhibitPrompt, deskPrompt;
    [Min(.5f)] public float entranceRadius = 2.4f;
    [Header("作品、問卷與座位")]
    public NavonLetterDisplay.Settings artwork = new();
    public ExhibitionSurveyPanel.Settings survey = new();
    public SurveySeats.Settings seats = new();
    [Header("對話與配音｜每一句皆可設定 Voice Clip 與 Anim Trigger")]
    public List<DialogueLine> invitation, reminder, earlyVisit, observe, discoverBack, understood;
    public List<DialogueLine> enterRoom, lookCloser, wrongBook, wrongPen, wrongSide, missingPen;
    public List<DialogueLine> correct, finish, afterDelivery;

    private TaskManager tasks;
    private DefectTaskProfile profile;
    private NavonLetterDisplay exhibit;
    private ExhibitionSurveyPanel paper;
    private SurveySeats layout;
    private bool entered, observed, bound;
    private string lastTrigger;
    private Animator clerk;
    private CanvasRenderer reticle;
    private float originalAlpha;
    private bool dimmed;
    private DialogueManager Dialogue => DialogueManager.Instance;
    private int Step => tasks.CurrentStepIndex;

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (artwork == null) return;
        var old = Gizmos.matrix;
        var color = Gizmos.color;
        Gizmos.color = Color.cyan;
        Gizmos.matrix = Matrix4x4.TRS(artwork.location, Quaternion.Euler(0,artwork.yaw,0),Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero,new Vector3(artwork.width,artwork.width*800/960,.02f));
        Gizmos.DrawRay(Vector3.zero,Vector3.back);
        Gizmos.matrix = old;
        Gizmos.color = color;
    }
#endif

    private void Awake()
    {
        if (PlayerPrefs.GetInt("SelectedDefect",0) != SimultanagnosiaController.Mode)
            enabled = false;
    }

    internal DefectTaskProfile CreateProfile()
    {
        if (!receptionist || !classroom || !entrance || !vision || !vision.view)
        {
            Debug.LogError("同時失認症任務缺少櫃台、教室、入口或視覺控制器。",this);
            enabled = false;
            return null;
        }
        tasks = GetComponent<TaskManager>();
        profile = new DefectTaskProfile
        {
            defectId = SimultanagnosiaController.Mode, modeDisplayName = "同時失認症", taskTitle = title,
            steps = new List<TaskStepData>
            {
                new() { stepDescription = meet, showThroughWallGuide = true,
                    waypointTarget = counterGuide ? counterGuide : receptionist.transform },
                new() { stepDescription = inspect, showThroughWallGuide = true },
                new() { stepDescription = deliver, showThroughWallGuide = true, waypointTarget = entrance }
            }
        };
        return profile;
    }

    private void Start()
    {
        if (profile == null || !Dialogue) { enabled = false; return; }
        if (!surveyFont) surveyFont = Dialogue.dialogueBodyText.font;
        // 本模式常用字採用同一套字重，其餘字仍使用原對話字型的後備字庫。
        if (surveyFont)
        {
            Dialogue.dialogueBodyText.font = surveyFont;
            if (Dialogue.speakerNameText) Dialogue.speakerNameText.font = surveyFont;
            if (tasks.panelCanvasGroup)
                foreach (var label in tasks.panelCanvasGroup.GetComponentsInChildren<TMP_Text>(true))
                    label.font = surveyFont;
        }
        var gaze = vision.view.GetComponent<GazeInteractor>();
        if (gaze && gaze.crosshairImage) reticle = gaze.crosshairImage.canvasRenderer;
        clerk = receptionist.GetComponent<Animator>();
        exhibit = new NavonLetterDisplay(artwork, surveyFont, exhibitPrompt, Examine);
        profile.steps[1].waypointTarget = exhibit.Board;
        layout = new SurveySeats(classroom,seats,deskPrompt,InspectDesk);
        paper = gameObject.AddComponent<ExhibitionSurveyPanel>();
        paper.Initialize(Dialogue,surveyFont,survey,artwork);
        Bind();
    }

    private void OnEnable()
    {
        if (paper) Bind();
    }

    private void Bind()
    {
        bound = true;
        receptionist.RuntimeInteraction = Talk;
        receptionist.SetRuntimePrompt(counterPrompt);
        exhibit.Board.gameObject.SetActive(true);
        layout.Bind();
        layout.EnableSearch(Step == 2);
    }

    private void OnDisable()
    {
        if (!bound) return;
        bound = false;
        DimReticle(false);
        if (receptionist && receptionist.RuntimeInteraction == Talk)
        {
            receptionist.RuntimeInteraction = null;
            receptionist.SetRuntimePrompt(null);
        }
        if (paper) paper.Hide();
        if (exhibit.Board) exhibit.Board.gameObject.SetActive(false);
        layout.Unbind();
    }

    private void OnDestroy()
    {
        if (exhibit != null && exhibit.Board) Destroy(exhibit.Board.gameObject);
    }

    private bool Ready => bound && tasks && Dialogue && DialogueManager.CanStartNewDialogue &&
        !PauseMenuManager.IsMenuOpen && Time.timeScale > 0 && !paper.Visible;

    private void DimReticle(bool reading)
    {
        if (!reticle || dimmed == reading) return;
        dimmed = reading;
        if (reading) originalAlpha = reticle.GetAlpha();
        reticle.SetAlpha(reading ? originalAlpha * artwork.reticleOpacity : originalAlpha);
    }

    private void Update()
    {
        if (!bound || PauseMenuManager.IsMenuOpen || Time.timeScale <= 0) return;
        DimReticle(!DialogueManager.IsDialogueOpen && exhibit.Refresh(vision));
        if (Step == 1)
        {
            // 退遠時恢復導引，近看時避免任務圖標壓在字母上。
            profile.steps[1].showThroughWallGuide =
                Vector3.Distance(vision.view.transform.position,exhibit.Board.position) > 3.25f;
        }
        if (Step != 2 || !Ready) return;
        Vector3 pos = vision.view.transform.position;
        if (!entered)
        {
            Vector3 offset = pos - entrance.position;
            offset.y = 0;
            if (offset.sqrMagnitude <= entranceRadius * entranceRadius || layout.Inside(pos))
            {
                entered = true;
                profile.steps[2].showThroughWallGuide = false;
                Dialogue.StartDialogue(enterRoom);
                return;
            }
        }
        layout.Observe(vision);
    }

    private void AnimateClerk(string next)
    {
        if (!clerk || !clerk.isActiveAndEnabled) return;
        if (!string.IsNullOrEmpty(lastTrigger) && lastTrigger != next)
            foreach (var p in clerk.parameters)
                if (p.type == AnimatorControllerParameterType.Trigger && p.name == lastTrigger)
                    clerk.ResetTrigger(p.nameHash);
        lastTrigger = next;
        int idle = Animator.StringToHash("Base Layer.Idle");
        if (string.IsNullOrEmpty(next) && clerk.HasState(0,idle)) clerk.CrossFadeInFixedTime(idle,.12f);
    }

    private void Talk(InteractableObject target)
    {
        if (!Ready) return;
        bool first = Step == 0;
        Dialogue.StartDialogue(first ? invitation : tasks.IsTaskCompleted ? afterDelivery : reminder, () =>
        {
            if (!this || !bound) return;
            AnimateClerk(null);
            if (first) tasks.CompleteSurveyStep(0);
        }, line => AnimateClerk(line.animTrigger), receptionist.GetComponent<NPCBehaviorController>());
    }

    private void Examine(InteractableObject target)
    {
        if (!Ready || !exhibit.CanRead(vision)) return;
        if (Step == 0) { Dialogue.StartDialogue(earlyVisit); return; }
        if (Step >= 2) { paper.Review(); return; }
        if (observed) Survey();
        else Dialogue.StartDialogue(observe, Survey);
    }

    private void Survey()
    {
        if (!this || !bound || Step != 1) return;
        observed = true;
        paper.Open(() => Dialogue.StartDialogue(discoverBack, () =>
        {
            if (!this || !bound) return;
            paper.OfferTurn(() => Dialogue.StartDialogue(understood, () =>
            {
                if (!this || !bound || Step != 1) return;
                profile.taskHint = seatHint;
                tasks.CompleteSurveyStep(1);
                layout.EnableSearch(true);
            }));
        }));
    }

    private void InspectDesk(InteractableObject desk)
    {
        if (!Ready || Step != 2) return;
        switch (layout.Check(desk))
        {
            case SurveySeats.Match.Incomplete: Dialogue.StartDialogue(lookCloser); break;
            case SurveySeats.Match.Book: Dialogue.StartDialogue(wrongBook); break;
            case SurveySeats.Match.Pen: Dialogue.StartDialogue(wrongPen); break;
            case SurveySeats.Match.Side: Dialogue.StartDialogue(wrongSide); break;
            case SurveySeats.Match.Missing: Dialogue.StartDialogue(missingPen); break;
            case SurveySeats.Match.Yes:
                Dialogue.StartDialogue(correct, () =>
                {
                    if (!this || !bound || Step != 2) return;
                    paper.Confirm(() => Dialogue.StartDialogue(finish, () =>
                    {
                        if (!this || !bound || Step != 2) return;
                        profile.steps[2].stepDescription = delivered;
                        profile.taskHint = "";
                        tasks.CompleteSurveyStep(2);
                        layout.EnableSearch(false);
                    }));
                });
                break;
        }
    }
}
