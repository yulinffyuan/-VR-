using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DB = ParanoidDialogueDatabase;

// TaskManager 的五步只記錄完成條件。停下、重新詢問與在路上交談都留在原步驟。
[DisallowMultipleComponent]
public sealed class ParanoidGroupTaskController : MonoBehaviour
{
    private enum Phase { Opening, Listening, Suspicion, FirstTry, Leaving, Seek, Walking, Returning, Join, Finished }
    private Phase phase;
    private TaskManager tasks;
    private DefectTaskProfile profile;
    private DB data;
    private DialogueManager dialogue;
    private DialogueChoicePanel panel;
    private ParanoidHeartbeatController heartbeat;
    private GroupConversationController group;
    private NPCCompanionController companion;
    private InteractableObject a, b, friend;
    private Transform player, center, friendMarker;
    private bool busy, rested;
    private int lastReply = -1;
    private const string Listen = "聆聽";
    private const string Join = "加入討論";

    private static InteractableObject Actor(string path)
    {
        var obj = GameObject.Find(path);
        return obj ? obj.GetComponent<InteractableObject>() : null;
    }

    private static Transform Marker(string name, Transform parent, Vector3 offset)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = offset;
        return t;
    }

    internal DefectTaskProfile Begin(TaskManager manager)
    {
        if (profile != null) return profile;
        data = Resources.Load<DB>("ParanoidDialogueDatabase");
        dialogue = DialogueManager.Instance;
        var movement = FindAnyObjectByType<PlayerMovement>();
        if (!data || !dialogue || !movement || !(a = Actor(data.route.a)) ||
            !(b = Actor(data.route.b)) || !(friend = Actor(data.route.friend)))
        {
            Debug.LogError("一起過去吧：請核對 ParanoidDialogueDatabase 的三位 NPC 路徑、玩家與對話管理器。", this);
            return null;
        }
        player = movement.transform;
        tasks = manager;
        center = Marker("小組討論", transform, Vector3.zero);
        center.position = (a.transform.position + b.transform.position) * .5f + Vector3.up * 1.55f;
        friendMarker = Marker("熟識的同學", friend.transform, Vector3.up * 1.5f);
        companion = friend.gameObject.AddComponent<NPCCompanionController>();
        companion.Initialize(player, center.position, data.route);
        panel = gameObject.AddComponent<DialogueChoicePanel>();
        panel.Initialize(dialogue);
        group = gameObject.AddComponent<GroupConversationController>();
        group.Initialize(a, b, companion, player, center, panel, data.route);
        heartbeat = gameObject.AddComponent<ParanoidHeartbeatController>();
        heartbeat.Initialize(data.heartbeat, FindAnyObjectByType<VisualEffectManager>());

        foreach (var actor in new[] { a, b, friend }) actor.RuntimeInteraction = Interact;
        friend.SetRuntimePrompt("與熟識的同學交談");
        GroupPrompt(Listen);
        profile = new DefectTaskProfile
        {
            defectId = VisualEffectManager.GroupDefectId, modeDisplayName = "被害妄想",
            taskTitle = "一起過去吧", taskHint = "",
            steps = new List<TaskStepData>
            {
                Step("與小組成員會合", center), Step("嘗試加入討論", center),
                Step("找熟識的同學聊聊", friendMarker), Step("和同學一起回到小組", center),
                Step(Join, center)
            }
        };
        StartCoroutine(Opening());
        return profile;
    }

    private static TaskStepData Step(string text, Transform marker) =>
        new() { stepDescription = text, waypointTarget = marker, showThroughWallGuide = true };

    private void GroupPrompt(string text)
    {
        a.SetRuntimePrompt(text);
        b.SetRuntimePrompt(text);
    }

    private bool Available => !busy && DialogueManager.CanStartNewDialogue &&
                              !PauseMenuManager.IsMenuOpen && Time.timeScale > 0;
    private bool Close => group.Distance <= data.route.clear;
    private bool BothHere => Close && companion.Alongside &&
        NPCCompanionController.Distance(friend.transform.position, center.position) <= data.route.clear + 1.7f;

    private void Update()
    {
        if (!heartbeat) return;
        var h = data.heartbeat;
        float strength = phase switch
        {
            Phase.Opening or Phase.Finished => 0,
            Phase.Listening => h.listening,
            Phase.Leaving => h.retreat,
            Phase.Seek when busy => h.seeking,
            Phase.Walking or Phase.Returning or Phase.Join => h.accompanied,
            _ => h.suspicious
        };
        heartbeat.Tick(group.Distance, strength, phase == Phase.Finished);
        // 自動交談期間不顯示無效的「聆聽」鍵；抵達並完成獨白才顯示加入。
        bool canTalk = !busy && (phase == Phase.FirstTry || phase == Phase.Leaving ||
            phase == Phase.Seek || phase == Phase.Join || phase == Phase.Finished);
        a.SetInteractable(canTalk);
        b.SetInteractable(canTalk);
        friend.SetInteractable(!busy);
        if (!Available) return;
        switch (phase)
        {
            case Phase.Leaving:
                if (group.Distance >= data.route.clear + 1.2f) Leave();
                break;
            case Phase.Walking:
                if (group.Distance <= data.route.audible) StartCoroutine(Return());
                break;
            case Phase.Returning:
                if (BothHere)
                {
                    companion.StayWithGroup();
                    Say(data.ready, () =>
                    {
                        phase = Phase.Join;
                        tasks.CompleteGroupStep(3);
                        GroupPrompt(Join);
                    });
                }
                break;
        }
    }

    private IEnumerator Opening()
    {
        yield return null;
        while (!Available) yield return null;
        Say(data.intro);
        while (!Available || group.Distance > data.route.audible) yield return null;
        phase = Phase.Listening;
        busy = true;
        yield return group.Play(data.distant, true, data.route.audible);
        while (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen) yield return null;
        phase = Phase.Suspicion;
        Say(data.suspect);
        while (!Available || !Close) yield return null;
        busy = true;
        yield return group.Play(data.near, false, data.route.clear + 1);
        while (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen || !Close) yield return null;
        Say(data.interpret, () =>
        {
            phase = Phase.FirstTry;
            GroupPrompt(Join);
            tasks.CompleteGroupStep(0);
        });
    }

    private void Interact(InteractableObject actor)
    {
        if (!Available) return;
        if (actor == friend)
        {
            companion.BeginConversation();
            if (phase == Phase.Seek) Say(rested ? data.askAgain : data.seek, Ask);
            else if (phase == Phase.Walking || phase == Phase.Returning || phase == Phase.Join)
                Reassure();
            else if (phase == Phase.Leaving) Leave();
            else Greeting(friend);
            return;
        }

        switch (phase)
        {
            case Phase.FirstTry:
                phase = Phase.Leaving;
                Say(data.attempt, () =>
                {
                    GroupPrompt(Listen);
                    var step = profile.steps[1];
                    step.stepDescription = "先離開小組，緩一緩";
                    step.showThroughWallGuide = false;
                    tasks.RefreshTaskUI();
                });
                break;
            case Phase.Leaving:
            case Phase.Seek:
                Say(data.retry);
                break;
            case Phase.Join:
                Say(data.join, () =>
                {
                    phase = Phase.Finished;
                    GroupPrompt(Listen);
                    tasks.CompleteGroupStep(4);
                });
                break;
            case Phase.Finished:
                Greeting(actor);
                break;
        }
    }

    // 不在任務中的一般交談保留原配音，但不執行舊模式的 UnityEvent。
    private void Greeting(InteractableObject actor)
    {
        var trigger = actor.GetComponent<DialogueTrigger>();
        if (!trigger || trigger.defaultDialogueLines.Count == 0) return;
        // 沿用日常語音，避免舊名牌把組員標為「可疑」。
        var who = actor == a ? DB.Speaker.A : actor == b ? DB.Speaker.B : DB.Speaker.Friend;
        var lines = trigger.defaultDialogueLines.ConvertAll(line => new DB.Line
        {
            speaker = who, text = line.content, voice = line.voiceClip,
            trigger = !string.IsNullOrWhiteSpace(line.animTrigger) ? line.animTrigger
                : who == DB.Speaker.B ? "talking2" : "talking"
        });
        Say(lines.ToArray());
    }

    private void Leave()
    {
        Say(data.leave, () =>
        {
            profile.steps[1].stepDescription = "嘗試加入討論";
            phase = Phase.Seek;
            tasks.CompleteGroupStep(1);
        });
    }

    private void Ask()
    {
        busy = true;
        panel.Ask(data.route, agree =>
        {
            rested = !agree;
            if (!agree) Say(data.rest);
            else Say(data.accept, () =>
            {
                phase = Phase.Walking;
                tasks.CompleteGroupStep(2);
                companion.StartFollowing();
                StartCoroutine(Depart());
            });
        });
    }

    private IEnumerator Depart()
    {
        busy = true;
        yield return new WaitForSeconds(1.25f);
        while (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen) yield return null;
        Say(data.together);
    }

    private IEnumerator Return()
    {
        busy = true;
        yield return group.Play(data.returnChat, false, data.route.audible);
        while (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen) yield return null;
        Say(data.returnThought, () => phase = Phase.Returning);
    }

    private void Reassure()
    {
        int count = data.reassure?.Length ?? 0;
        if (count == 0) return;
        int index = UnityEngine.Random.Range(0, count);
        if (count > 1 && index == lastReply) index = (index + 1) % count;
        lastReply = index;
        Say(new[] { data.reassure[index] });
    }

    private void Say(DB.Line[] script, Action complete = null)
    {
        busy = true;
        var lines = new List<DialogueLine>();
        var speakers = new Dictionary<DialogueLine, DB.Speaker>();
        if (script != null)
            foreach (var entry in script)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.text)) continue;
                var line = new DialogueLine
                {
                    content = entry.text, speakerName = DB.DisplayName(entry.speaker),
                    voiceClip = entry.voice, animTrigger = entry.trigger
                };
                speakers.Add(line, entry.speaker);
                lines.Add(line);
            }
        dialogue.StartDialogue(lines, () =>
        {
            group.Silence();
            busy = false;
            complete?.Invoke();
        }, line => group.Pose(speakers[line], line));
    }

    private void OnDestroy()
    {
        foreach (var obj in new[] { a, b, friend })
            if (obj && obj.RuntimeInteraction == Interact) obj.RuntimeInteraction = null;
    }
}
