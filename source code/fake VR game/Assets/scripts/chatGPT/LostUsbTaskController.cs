using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
using Database = LostUsbDialogueDatabase;

// 等教室完成配置、TaskManager 載入模式之後才為同一局的座位命名。
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class LostUsbTaskController : MonoBehaviour
{
    [SerializeField] private StudentNameDatabase studentNames;
    [SerializeField] private ClassroomDeskRandomizer classroom;
    [SerializeField] private InteractableObject receptionist;
    [SerializeField] private PlayerMovement player;

    private const int Accept = 0, FirstSearch = 1, Confirm = 2, SecondSearch = 3, Return = 4;
    private readonly Dictionary<InteractableObject, string> seats = new();
    private StudentNameDatabase.Student actual, heard;
    private InteractableObject actualDesk, heardDesk;
    private TaskManager tasks;
    private WrittenNotePanel note;
    private LostUsbPhrasePanel phrases;
    private int conversation;
    private bool visitedActual;
    private string lastClerkTrigger;
    private static readonly int ClerkIdle = Animator.StringToHash("Base Layer.Idle");
    private int Step => tasks.CurrentStepIndex;
    private LostUsbDialogueDatabase Dialogue => studentNames.dialogues;

    private void Start()
    {
        if (!studentNames || !Dialogue)
        {
            Debug.LogError("遺落的隨身碟：請在 LostUsbVoices 指定對話資料檔。", this);
            enabled = false;
            return;
        }
        tasks = TaskManager.Instance;
        var profile = tasks?.taskProfiles.Find(p => p.defectId == VisualEffectManager.PsychosisDefectId);
        if (profile == null || profile.steps.Count != 5 || !classroom || !receptionist ||
            !player || !DialogueManager.Instance || !AssignDesks())
        {
            Debug.LogError("遺落的隨身碟：請檢查五步任務、場景參照、兩張可互動的桌子及不重複的姓名。", this);
            enabled = false;
            return;
        }

        // 顯示的是角色聽見的姓名。真正的目標只用物件身分判定。
        foreach (int index in new[] { FirstSearch, SecondSearch })
            profile.steps[index].stepDescription = profile.steps[index].stepDescription.Replace("{姓名}", heard.fullName);
        profile.steps[FirstSearch].waypointTarget = classroom.GetOrCreateWaypointAnchor(heardDesk.transform);
        note = gameObject.AddComponent<WrittenNotePanel>();
        note.Initialize(player, actual.fullName);
        phrases = gameObject.AddComponent<LostUsbPhrasePanel>();
        phrases.Initialize(DialogueManager.Instance);
        Bind();
    }

    private void OnEnable()
    {
        if (note) Bind();
    }

    private void Bind()
    {
        receptionist.RuntimeInteraction = Interact;
        receptionist.SetRuntimePrompt("與櫃檯女孩交談");
        foreach (var pair in seats)
        {
            pair.Key.RuntimeInteraction = Interact;
            pair.Key.SetRuntimePrompt($"查看{pair.Value}的座位");
        }
        note.enabled = true;
        note.SetAvailable(Step == SecondSearch || Step == Return);
    }

    private void OnDisable()
    {
        ++conversation;
        if (phrases) phrases.Hide();
        UpdateClerkAnimation(null);
        if (note) note.enabled = false;
        Unbind(receptionist);
        foreach (var desk in seats.Keys) Unbind(desk);
    }

    private void Unbind(InteractableObject target)
    {
        if (!target || target.RuntimeInteraction != Interact) return;
        target.RuntimeInteraction = null;
        target.SetRuntimePrompt(null);
    }

    private static void Shuffle<T>(List<T> items)
    {
        for (int i = items.Count - 1; i > 0; --i)
        {
            int j = Random.Range(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private bool AssignDesks()
    {
        var names = new HashSet<string>();
        var pool = new List<StudentNameDatabase.Student>();
        foreach (var person in studentNames.students)
            if (person != null && !string.IsNullOrWhiteSpace(person.fullName) && names.Add(person.fullName))
                pool.Add(person);
        if (pool.Count < 2) return false;
        Shuffle(pool);
        actual = pool[0];
        heard = pool[1];

        var desks = new List<InteractableObject>();
        foreach (var obj in classroom.DistractorDesks)
            if (obj && obj.TryGetComponent(out InteractableObject desk) && desk.isInteractable)
                desks.Add(desk);
        if (desks.Count < 2) return false;
        Shuffle(desks);
        heardDesk = desks[0];
        actualDesk = desks.Find(d => (d.transform.position - heardDesk.transform.position).sqrMagnitude >= 25f);
        if (!actualDesk) actualDesk = desks[1];
        desks.Remove(actualDesk);
        desks.Remove(heardDesk);
        if (classroom.TargetDesk && classroom.TargetDesk.TryGetComponent(out InteractableObject original))
            desks.Add(original);

        var others = new List<string>();
        foreach (string name in studentNames.otherStudents)
            if (!string.IsNullOrWhiteSpace(name) && names.Add(name)) others.Add(name);
        if (others.Count < desks.Count) return false;
        Shuffle(others);
        seats.Add(heardDesk, heard.fullName);
        seats.Add(actualDesk, actual.fullName);
        for (int i = 0; i < desks.Count; ++i) seats.Add(desks[i], others[i]);
        return true;
    }

    private void Update()
    {
        if (Step != SecondSearch) return;
        var step = tasks.GetCurrentStepData();
        if (step == null || !step.showThroughWallGuide) return;
        Vector3 local = classroom.transform.InverseTransformPoint(player.transform.position);
        Vector2 size = classroom.roomAreaSize;
        bool inside = Mathf.Abs(local.x) <= size.x * .5f && Mathf.Abs(local.z) <= size.y * .5f;
        bool arrived = step.waypointTarget &&
            (player.transform.position - step.waypointTarget.position).sqrMagnitude <= 6.25f;
        if (inside || arrived) step.showThroughWallGuide = false;
    }

    // 每次互動才產生本局文字，不把抽到的名字或錄音寫回共用資產。
    private sealed class TaskLine : DialogueLine
    {
        public bool overlap;
        public bool overlayName;
    }

    private string Expand(string text, string deskName)
    {
        return (text ?? string.Empty)
            .Replace("{正確姓名}", actual.fullName)
            .Replace("{錯誤姓名}", heard.fullName)
            .Replace("{當前座位}", deskName ?? string.Empty);
    }

    private void Play(List<LostUsbDialogueDatabase.Entry> section, System.Action onComplete = null,
        string deskName = null, List<LostUsbDialogueDatabase.Entry> followUp = null,
        bool phraseSpoken = false)
    {
        var lines = new List<DialogueLine>();
        var npc = deskName == null ? receptionist.GetComponent<NPCBehaviorController>() : null;
        bool overlapAssigned = false;

        void Append(List<LostUsbDialogueDatabase.Entry> entries)
        {
            if (entries == null) return;
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.content)) continue;
                if (phraseSpoken && entry.replaceWithPhrase) continue;
                if (entries == Dialogue.found && entry.onlyIfVisited && !visitedActual) continue;
                bool instruction = entry.sound == Database.Sound.Instruction;
                bool first = instruction && entries == Dialogue.intro && !overlapAssigned;
                bool overlayName = first && studentNames.nameOverlayOpacity > 0f && entry.content.Contains("{錯誤姓名}");
                string template = overlayName
                    ? entry.content.Replace("{錯誤姓名}", "<nobr>{錯誤姓名}</nobr>")
                    : entry.content;
                string text = Expand(template, deskName);
                if (string.IsNullOrWhiteSpace(text)) continue;

                var clip = entry.ResolveClip(studentNames, actual);
                // 沒有完整配音也要呈現姓名字幕，但不單獨播放正確姓名。
                bool overlap = first && clip && heard.overlapNameClip &&
                    actual.nameStartSeconds >= 0f && actual.nameStartSeconds < clip.length;
                if (first) overlapAssigned = true;
                if (instruction && !overlap) clip = null;
                lines.Add(new TaskLine
                {
                    speakerName = Expand(entry.speakerName, deskName),
                    content = text,
                    voiceClip = clip,
                    animTrigger = npc ? entry.AnimationTrigger : string.Empty,
                    overlap = overlap,
                    overlayName = overlayName
                });
            }
        }

        Append(section);
        Append(followUp);
        int token = conversation;
        DialogueManager.Instance.StartDialogue(lines, () =>
        {
            if (token != conversation || !isActiveAndEnabled) return;
            if (npc) UpdateClerkAnimation(null);
            onComplete?.Invoke();
        }, line =>
        {
            if (token != conversation || !isActiveAndEnabled) return;
            var current = (TaskLine)line;
            if (npc)
            {
                UpdateClerkAnimation(current.animTrigger);
                if (string.IsNullOrEmpty(current.animTrigger)) npc.StopTalking();
            }
            if (current.overlap && PerceptualAudioManager.Instance)
                PerceptualAudioManager.Instance.OverlapSpokenName(heard.overlapNameClip,
                    actual.nameStartSeconds, studentNames.clerkGain, studentNames.overlapGain);
            if (current.overlayName)
                DialogueManager.Instance.OverlayName(heard.fullName, actual.fullName, actual.nameStartSeconds,
                    studentNames.silentOverlapSeconds, studentNames.nameOverlayOpacity);
        }, npc);
    }

    // NPCBehaviorController 已觸發本句動作。快轉時只清掉上一句尚未消耗的不同 Trigger。
    private void UpdateClerkAnimation(string next)
    {
        string previous = lastClerkTrigger;
        lastClerkTrigger = next;
        if (string.IsNullOrEmpty(previous) || previous == next || !receptionist) return;

        var animator = receptionist.GetComponent<Animator>();
        if (!animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController) return;
        animator.ResetTrigger(previous);
        if (!string.IsNullOrEmpty(next) || !animator.HasState(0, ClerkIdle)) return;

        var target = animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0)
            : animator.GetCurrentAnimatorStateInfo(0);
        if (target.fullPathHash != ClerkIdle)
            animator.CrossFadeInFixedTime(ClerkIdle, 0.12f, 0);
    }

    private void Interact(InteractableObject target)
    {
        if (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen) return;
        if (target == receptionist) AtCounter();
        else AtDesk(target);
    }

    // 只有原本任務的最後一段 Complete 可以推進步驟。回顧及求助都不重播委託的姓名重疊。
    private void PlayPuzzle(Database.Puzzle puzzle, System.Action complete,
        List<Database.Entry> prefix = null, List<Database.Entry> after = null,
        List<Database.Entry> ending = null)
    {
        int token = ++conversation;
        int startStep = Step;
        bool Current() => token == conversation && isActiveAndEnabled && Step == startStep;
        void Finish(bool spoken)
        {
            if (!Current()) return;
            Play(after, () =>
            {
                if (!Current()) return;
                ++conversation;
                complete();
            }, followUp: ending, phraseSpoken: spoken);
        }

        string Fill(string text) => Expand(text, null);
        var original = after?.Find(e => e != null && e.replaceWithPhrase);
        string speaker = original == null ? "我" : Fill(original.speakerName);
        var main = new LostUsbPhraseRound(puzzle?.main, Fill, speaker, original?.ResolveClip(studentNames, actual));
        if (puzzle == null || !puzzle.enabled || !main.Valid ||
            puzzle.before == null || !puzzle.before.Exists(e => e != null && !string.IsNullOrWhiteSpace(e.content)))
        {
            if (puzzle != null && puzzle.enabled)
                Debug.LogWarning("拼句缺少前導對話或有效答案，這次沿用原對話。", Dialogue);
            Play(prefix, () => Finish(false));
            return;
        }

        var guides = new List<(Database.Entry question, LostUsbPhraseRound round)>();
        if (puzzle.help != null)
            foreach (var guide in puzzle.help)
            {
                if (guide?.question == null || string.IsNullOrWhiteSpace(guide.question.content)) continue;
                var round = new LostUsbPhraseRound(guide.reply, Fill, speaker, alreadySaid: guide.alreadySaid);
                if (round.Valid) guides.Add((guide.question, round));
            }

        void Ask(int index)
        {
            if (!Current()) return;
            if (index >= guides.Count) { Finish(true); return; }
            var guide = guides[index];
            guide.round.Picks.Clear();
            Play(new List<Database.Entry> { guide.question }, () => Present(index));
        }

        void Present(int index)
        {
            if (!Current()) return;
            bool guided = index >= 0;
            var round = guided ? guides[index].round : main;
            void History() => Play(puzzle.before, () => Present(-1));
            void Help()
            {
                if (guided) Present(-1);
                else if (guides.Count > 0) Ask(0);
                else { main.Suggest(); Present(-1); }
            }
            void Sent()
            {
                if (!Current()) return;
                if (round.Accepted)
                {
                    if (guided) Ask(index + 1);
                    else Finish(true);
                }
                else if (guided || guides.Count == 0)
                {
                    round.Suggest();
                    Present(index);
                }
                else
                {
                    int next = 0;
                    while (next + 1 < guides.Count && guides[next].round.CoveredBy(main.Sentence)) next++;
                    Ask(next);
                }
            }
            phrases.Show(round, guided ? null : History, Help, Sent, guides.Count > 0);
        }

        Play(prefix, () => Present(-1), followUp: puzzle.before);
    }

    private void AtCounter()
    {
        switch (Step)
        {
            case Accept:
                PlayPuzzle(Dialogue.acceptPuzzle, () => tasks.CompleteUsbStep(Accept), prefix: Dialogue.intro);
                break;
            case FirstSearch:
                Play(Dialogue.counterReminder);
                break;
            case Confirm:
                PlayPuzzle(Dialogue.confirmPuzzle, () =>
                {
                    tasks.CompleteUsbStep(Confirm);
                    note.SetAvailable(true);
                    note.Show();
                }, after: Dialogue.confirm);
                break;
            case SecondSearch:
                Play(Dialogue.repeatConfirm, note.Show);
                break;
            case Return:
                PlayPuzzle(Dialogue.returnPuzzle, () =>
                {
                    note.SetAvailable(false);
                    tasks.CompleteUsbStep(Return);
                }, after: Dialogue.handover, ending: Dialogue.debrief);
                break;
            default:
                Play(Dialogue.completedCounter);
                break;
        }
    }

    private void AtDesk(InteractableObject desk)
    {
        string name = seats[desk];
        switch (Step)
        {
            case Accept:
                Play(Dialogue.deskBefore, deskName: name);
                break;
            case FirstSearch when desk != heardDesk:
                if (desk == actualDesk) visitedActual = true;
                Play(Dialogue.earlyOther, deskName: name);
                break;
            case FirstSearch:
                Play(Dialogue.wrongSearch, () =>
                {
                    tasks.GetCurrentStepData().stepDescription = $"已搜尋{heard.fullName}的座位";
                    tasks.CompleteUsbStep(FirstSearch);
                }, name);
                break;
            case Confirm:
                Play(Dialogue.beforeConfirm, deskName: name);
                break;
            case SecondSearch when desk != actualDesk:
                Play(desk == heardDesk ? Dialogue.sameDesk : Dialogue.otherDesk,
                    deskName: name, followUp: Dialogue.noteReminder);
                break;
            case SecondSearch:
                Play(Dialogue.found, () =>
                {
                    tasks.GetCurrentStepData().stepDescription = "已取得隨身碟";
                    tasks.CompleteUsbStep(SecondSearch);
                }, name);
                break;
            case Return:
                Play(Dialogue.afterPickup, deskName: name);
                break;
            default:
                Play(Dialogue.completedDesk, deskName: name);
                break;
        }
    }
}
