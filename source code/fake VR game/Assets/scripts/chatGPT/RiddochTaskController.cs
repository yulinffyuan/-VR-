using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

// 模式 11 的任務獨立於後製，重玩接球不會重新結算或關閉視覺效果。
[DisallowMultipleComponent, RequireComponent(typeof(TaskManager)), DefaultExecutionOrder(1100)]
public sealed class RiddochTaskController : MonoBehaviour
{
    [Header("場景連結｜里多克現象（11）")]
    public NPCBehaviorController walker;
    public BallCatchingChallenge challenge;
    public GazeInteractor gaze;
    [Header("任務卡與互動提示")]
    public string title = "陪我練習一下吧！";
    public string findFriend = "和走廊上散步的同學聊聊天";
    public string findPartner = "前往展間，尋找想練球的同學";
    public string practice = "接住同學拋來的球";
    public string searchHint = "靠近時標記會淡出，留意移動的灰影。";
    public string practiceHint = "球靠近時按下互動鍵。漏接可以再試。";
    public string talkPrompt = "打招呼";
    public string replayPrompt = "再練一次";
    [Header("對話與配音｜第一句的說話者為？？？")]
    public List<DialogueLine> encounter = new();
    public List<DialogueLine> reminder = new();
    public List<DialogueLine> earlyVisit = new();
    public List<DialogueLine> invitation = new();
    public List<DialogueLine> conclusion = new();
    public List<DialogueLine> replay = new();

    [Header("走廊巡邏｜保留靠大廳的一端")]
    [Min(3)] public float patrolLength = 16;
    [Min(.1f)] public float walkingSpeed = 1.5f;
    [Min(0)] public float waypointPause = 2.5f;
    [Header("導引距離（公尺）與找不到人時的提示")]
    [Min(0)] public float friendFadeStart = 15, friendFadeEnd = 8;
    [Min(0)] public float partnerFadeStart = 6, partnerFadeEnd = 3;
    [Min(0)] public float assistDelay = 10;
    [Range(0,1)] public float assistAlpha = .45f;
    [Header("展間揮手｜僅在等候玩家交談時播放")]
    public AnimationClip wave;
    [Min(0)] public float waveDistance = 6;
    [Min(.1f)] public float waveInterval = 5;
    [Min(.1f)] public float waveDuration = 3;
    [Range(.25f,2)] public float waveSpeed = 1;
    [Header("接球｜每輪開始時套用")]
    public PracticeSettings settings = new();

    [Serializable]
    public class PracticeSettings
    {
        [Min(1)] public int catches = 3;
        [Min(.05f)] public float diameter = .3f;
        [Min(.5f)] public float speed = 4.5f;
        [Min(0)] public float interval = 2.5f, arcHeight = .4f;
        [Min(.05f)] public float near = .35f, far = 2;
        public BallCatchingChallenge.VariableBallMode speedMode = BallCatchingChallenge.VariableBallMode.RandomMix;
        [Range(0,1)] public float variation = .4f;

        internal static PracticeSettings Read(BallCatchingChallenge c) => new()
        {
            catches = c.requiredCatches, diameter = c.ballDiameter, speed = c.ballSpeed,
            interval = c.intervalBetweenThrows, arcHeight = c.throwArcHeight, near = c.minCatchDistance,
            far = c.maxCatchDistance, speedMode = c.variableSpeedMode, variation = c.speedVariationIntensity
        };

        internal void Apply(BallCatchingChallenge c)
        {
            c.requiredCatches = Mathf.Max(1, catches);
            c.ballDiameter = diameter;
            c.ballSpeed = speed;
            c.intervalBetweenThrows = interval;
            c.throwArcHeight = arcHeight;
            c.minCatchDistance = near;
            c.maxCatchDistance = Mathf.Max(near + .05f, far);
            c.variableSpeedMode = speedMode;
            c.speedVariationIntensity = variation;
        }
    }

    private TaskManager tasks;
    private DefectTaskProfile profile;
    private InteractableObject friend, partner;
    private NPCBehaviorController pitcher;
    private PracticeSettings original;
    private List<Transform> route;
    private Transform shortRoute;
    private NavMeshAgent agent;
    private float oldSpeed, oldPause, lookingTime, nextWave, waveEnd;
    private PlayableGraph waveGraph;
    private bool bound, playing, originalFacing;
    private float originalRadius;

    internal DefectTaskProfile CreateProfile()
    {
        if (!walker || !challenge || !gaze)
        {
            Debug.LogError("請在里多克任務中綁定兩位同學與視線互動元件。", this);
            enabled = false;
            return null;
        }
        lookingTime = nextWave = 0;
        profile = new DefectTaskProfile
        {
            defectId = RiddochModeController.Mode, modeDisplayName = "里多克現象",
            taskTitle = title, taskHint = searchHint,
            steps = new List<TaskStepData>
            {
                new() { stepDescription = findFriend, waypointTarget = walker.transform, showThroughWallGuide = true },
                new() { stepDescription = findPartner, waypointTarget = challenge.transform, showThroughWallGuide = true },
                new() { stepDescription = practice }
            }
        };
        return profile;
    }

    private void Awake()
    {
        if (PlayerPrefs.GetInt("SelectedDefect",0) != RiddochModeController.Mode) enabled = false;
    }

    private void Start()
    {
        tasks = GetComponent<TaskManager>();
        if (profile == null || !walker || !challenge || !gaze ||
            !walker.TryGetComponent(out friend) || !challenge.TryGetComponent(out partner) ||
            !challenge.TryGetComponent(out pitcher))
        {
            Debug.LogError("里多克任務缺少走廊同學、接球同學或互動設定。", this);
            enabled = false;
            return;
        }
        Bind();
    }

    private void OnEnable()
    {
        if (tasks && partner && friend) Bind();
    }

    private void Bind()
    {
        if (bound) return;
        bound = true;
        ApplyTaskFont();
        friend.RuntimeInteraction = TalkToFriend;
        partner.RuntimeInteraction = TalkToPartner;
        friend.SetRuntimePrompt(talkPrompt);
        partner.SetRuntimePrompt(tasks.IsTaskCompleted ? replayPrompt : talkPrompt);
        gaze.catchFocus = challenge;
        original = PracticeSettings.Read(challenge);
        challenge.riddochPractice = this;
        originalFacing = pitcher.facePlayerWhenApproaching;
        originalRadius = pitcher.noticeRadius;
        ShortenRoute();
    }

    // 只在里多克任務綁定時替換場景內的文字，避免改動其他模式共用的字型資產。
    private void ApplyTaskFont()
    {
        var font = Resources.Load<TMP_FontAsset>("RiddochTaskTC");
        if (!font) return;

        void Apply(TMP_Text label)
        {
            if (label) label.font = font;
        }

        if (tasks.panelCanvasGroup)
            foreach (var label in tasks.panelCanvasGroup.GetComponentsInChildren<TMP_Text>(true))
                Apply(label);

        var dialogue = DialogueManager.Instance;
        if (dialogue)
        {
            Apply(dialogue.speakerNameText);
            Apply(dialogue.dialogueBodyText);
            Apply(dialogue.continueHintText);
        }
        Apply(gaze.promptActionText);
        Apply(gaze.keyIconText);
        Apply(challenge.statusPromptText);
    }

    private void ShortenRoute()
    {
        route = walker.waypoints;
        oldPause = walker.waitTimeAtWaypoint;
        walker.waitTimeAtWaypoint = waypointPause;
        agent = walker.GetComponent<NavMeshAgent>();
        if (!agent) return;
        oldSpeed = agent.speed;
        agent.speed = walkingSpeed;
        if (route == null || route.Count != 4 || route.Exists(t => !t)) return;

        // 原來四點依序為遠端兩角及近端兩角。沿兩條長邊內縮，不動共用路徑點。
        shortRoute = new GameObject("里多克｜走廊折返點").transform;
        shortRoute.SetParent(transform, false);
        var local = new List<Transform>(route);
        for (int i = 0; i < 2; i++)
        {
            var corner = new GameObject("Turn " + i).transform;
            corner.SetParent(shortRoute, false);
            Vector3 position = Vector3.MoveTowards(route[3-i].position, route[i].position, patrolLength);
            corner.position = NavMesh.SamplePosition(position, out var hit, 1.5f, agent.areaMask)
                ? hit.position : position;
            local[i] = corner;
        }
        walker.waypoints = local;
        if (agent.isOnNavMesh) agent.SetDestination(local[0].position);
    }

    private bool CanTalk => bound && tasks && DialogueManager.Instance &&
        DialogueManager.CanStartNewDialogue && !challenge.IsRunning && !playing;

    private void TalkToFriend(InteractableObject target)
    {
        if (!CanTalk) return;
        if (tasks.CurrentStepIndex != 0)
        {
            DialogueManager.Instance.StartDialogue(reminder, onComplete: ResumeWalk, speakerNpc: walker);
            return;
        }
        DialogueManager.Instance.StartDialogue(encounter, onComplete: () =>
        {
            if (!this || !bound) return;
            ResumeWalk();
            lookingTime = 0;
            tasks.CompleteRiddochStep(0);
        }, speakerNpc: walker);
    }

    private void ResumeWalk()
    {
        // walk_animation 的 thinking 和 apporved 沒有有效的離開條件。
        // 只復原本次對話的姿勢，仍由 NPCBehaviorController 決定何時移動。
        if (!this || !bound || !walker || !walker.TryGetComponent<Animator>(out var animator)) return;
        int idle = Animator.StringToHash("Base Layer.idle");
        if (!animator.isActiveAndEnabled || !animator.HasState(0, idle)) return;
        foreach (var p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(p.nameHash);
        animator.CrossFadeInFixedTime(idle, .18f, 0);
    }

    private void TalkToPartner(InteractableObject target)
    {
        if (!CanTalk) return;
        StopWave();
        if (tasks.CurrentStepIndex == 0)
            DialogueManager.Instance.StartDialogue(earlyVisit);
        else if (tasks.IsTaskCompleted)
            DialogueManager.Instance.StartDialogue(replay, onComplete: BeginPractice, speakerNpc: pitcher);
        else if (tasks.CurrentStepIndex == 1)
            DialogueManager.Instance.StartDialogue(invitation, onComplete: BeginPractice, speakerNpc: pitcher);
        else if (tasks.CurrentStepIndex == 2) BeginPractice();
    }

    private void BeginPractice()
    {
        if (!this || !bound || !tasks || playing || challenge.IsRunning) return;
        if (!tasks.IsTaskCompleted)
        {
            profile.taskHint = practiceHint;
            tasks.CompleteRiddochStep(1);
            if (tasks.CurrentStepIndex != 2) return;
        }
        settings.Apply(challenge);
        challenge.StartChallenge();
        playing = challenge.IsRunning;
        ShowScore(0);
    }

    internal void ShowScore(int score)
    {
        if (!playing || tasks.CurrentStepIndex != 2) return;
        profile.steps[2].stepDescription = $"{practice}（{score} / {challenge.requiredCatches}）";
        tasks.RefreshTaskUI();
    }

    internal void Finish()
    {
        void Done()
        {
            if (!this || !bound || !playing) return;
            playing = false;
            original.Apply(challenge);
            partner.SetRuntimePrompt(replayPrompt);
            if (!tasks.IsTaskCompleted)
            {
                tasks.CompleteRiddochStep(2);
                challenge.onChallengeCompleted?.Invoke();
            }
        }
        if (DialogueManager.Instance)
            DialogueManager.Instance.StartDialogue(conclusion, onComplete: Done, speakerNpc: pitcher);
        else Done();
    }

    internal float GuideAlpha(Transform target, float distance)
    {
        if (!bound) return 1;
        bool first = tasks.CurrentStepIndex == 0 && target == walker.transform;
        if (!first && !(tasks.CurrentStepIndex == 1 && target == challenge.transform)) return 1;
        float end = first ? friendFadeEnd : partnerFadeEnd;
        float start = Mathf.Max(end + .1f, first ? friendFadeStart : partnerFadeStart);
        lookingTime = distance > start ? 0 : lookingTime + Time.deltaTime;
        float hint = lookingTime >= assistDelay ? assistAlpha : 0;
        return Mathf.Max(hint, Mathf.InverseLerp(end, start, distance));
    }

    private void Update()
    {
        if (!bound || Time.timeScale <= 0) return;
        var delta = gaze.transform.position - pitcher.transform.position;
        delta.y = 0;
        if (tasks.CurrentStepIndex != 1 || DialogueManager.IsDialogueOpen ||
            delta.sqrMagnitude > waveDistance * waveDistance)
        {
            StopWave();
            return;
        }
        if (waveGraph.IsValid() && Time.time >= waveEnd) StopWave();
        if (waveGraph.IsValid() || !wave || Time.time < nextWave || !challenge.npcAnimator) return;
        // 直接播放現有 Humanoid 動作，不改其他情境共用的 Animator Controller。
        pitcher.facePlayerWhenApproaching = true;
        pitcher.noticeRadius = waveDistance;
        var playable = AnimationPlayableUtilities.PlayClip(challenge.npcAnimator, wave, out waveGraph);
        playable.SetSpeed(waveSpeed);
        waveEnd = Time.time + Mathf.Min(waveDuration, wave.length / waveSpeed);
        nextWave = Time.time + waveInterval;
    }

    private void StopWave()
    {
        if (!waveGraph.IsValid()) return;
        // Destroy 會延後到本幀結束。先解除輸出，讓同一幀的第一句能驅動 Animator。
        var output = (AnimationPlayableOutput)waveGraph.GetOutput(0);
        output.SetTarget(null);
        waveGraph.Destroy();
        pitcher.facePlayerWhenApproaching = originalFacing;
        pitcher.noticeRadius = originalRadius;
    }

    private void OnDisable()
    {
        if (!bound) return;
        bound = false;
        StopWave();
        if (friend && friend.RuntimeInteraction == TalkToFriend)
        {
            friend.RuntimeInteraction = null;
            friend.SetRuntimePrompt(null);
        }
        if (partner && partner.RuntimeInteraction == TalkToPartner)
        {
            partner.RuntimeInteraction = null;
            partner.SetRuntimePrompt(null);
        }
        if (gaze && gaze.catchFocus == challenge) gaze.catchFocus = null;
        if (challenge && challenge.riddochPractice == this)
        {
            if (playing) challenge.StopChallenge();
            original.Apply(challenge);
            challenge.riddochPractice = null;
        }
        playing = false;
        if (walker)
        {
            walker.waypoints = route;
            walker.waitTimeAtWaypoint = oldPause;
        }
        if (agent) agent.speed = oldSpeed;
        if (shortRoute) Destroy(shortRoute.gameObject);
    }
}
