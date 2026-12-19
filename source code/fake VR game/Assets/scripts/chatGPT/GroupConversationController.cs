using System.Collections;
using UnityEngine;
using DB = ParanoidDialogueDatabase;

// 同一錄音只往前播放。按距離調節音量、頻寬，遠處清晰片段由相對時間決定。
public sealed class GroupConversationController : MonoBehaviour
{
    // 快速略過、換人或離開聽距時，撤回尚未被 Animator 消耗的指令。
    internal static bool HasTrigger(Animator animator, string trigger)
    {
        if (!animator || string.IsNullOrWhiteSpace(trigger)) return false;
        foreach (var p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Trigger && p.name == trigger) return true;
        return false;
    }

    private sealed class Member
    {
        internal readonly NPCBehaviorController actor;
        internal readonly AudioSource source;
        internal readonly AudioLowPassFilter filter;
        private readonly Quaternion facing;
        private static readonly int Listening = Animator.StringToHash("Base Layer.Listening");
        private readonly Animator animator;
        private string trigger;
        internal Member(InteractableObject target)
        {
            actor = target.GetComponent<NPCBehaviorController>();
            facing = target.transform.rotation;
            animator = target.GetComponent<Animator>();
            if (animator)
            {
                // 兩位組員的位置由場景決定，手勢不能把她們移出小組。
                animator.applyRootMotion = false;
                Listen();
            }
            var go = new GameObject("GroupSpeech");
            go.transform.SetParent(target.transform, false);
            go.transform.localPosition = Vector3.up * 1.45f;
            source = go.AddComponent<AudioSource>();
            source.spatialBlend = .8f;
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            // 距離衰減由本腳本套用一次，保留聲音方向。
            source.minDistance = 24;
            source.maxDistance = 40;
#if !UNITY_WEBGL || UNITY_EDITOR
            filter = go.AddComponent<AudioLowPassFilter>();
#endif
        }

        internal void Pose(DialogueLine line, bool background)
        {
            if (!actor) return;
            trigger = line.animTrigger;
            actor.SpeakingInBackground = background;
            actor.ApplyDialogueLine(line, background ? DialogueFacePlayerMode.DoNotFacePlayer : DialogueFacePlayerMode.FacePlayer);
        }

        internal void End()
        {
            source.Stop();
            Listen();
        }

        internal void Listen()
        {
            if (actor)
            {
                actor.SpeakingInBackground = false;
                actor.StopTalking();
            }
            if (HasTrigger(animator, trigger)) animator.ResetTrigger(trigger);
            trigger = null;
            if (animator && animator.HasState(0, Listening))
                animator.CrossFadeInFixedTime(Listening, .12f, 0);
        }

        internal void ResetFacing()
        {
            if (actor) actor.transform.rotation = Quaternion.Slerp(actor.transform.rotation, facing, 5 * Time.deltaTime);
        }
    }

    private Member a, b, speaking;
    private NPCCompanionController friend;
    private Transform player, group;
    private DialogueChoicePanel ui;
    private DB.Route route;
    private bool friendSpeaking;
    public float Distance => NPCCompanionController.Distance(player.position, group.position);

    internal void Initialize(InteractableObject first, InteractableObject second, NPCCompanionController companion,
        Transform viewer, Transform center, DialogueChoicePanel panel, DB.Route settings)
    {
        a = new Member(first);
        b = new Member(second);
        friend = companion;
        player = viewer;
        group = center;
        ui = panel;
        route = settings;
    }

    private void Update()
    {
        if (!DialogueManager.IsDialogueOpen && a != null)
        {
            a.ResetFacing();
            b.ResetFacing();
        }
    }

    internal void Silence()
    {
        speaking?.End();
        speaking = null;
        if (friendSpeaking) friend.Speak(false);
        friendSpeaking = false;
        ui.Subtitle(null);
    }

    internal void Pose(DB.Speaker who, DialogueLine line, bool background = false)
    {
        Silence();
        speaking = who == DB.Speaker.A ? a : who == DB.Speaker.B ? b : null;
        speaking?.Pose(line, background);
        if (who == DB.Speaker.Friend)
        {
            friendSpeaking = true;
            friend.Speak(true, line.animTrigger);
        }
    }

    private static float Clarity(Vector2[] windows, float t)
    {
        if (windows == null || windows.Length == 0) return 1;
        float best = 0;
        foreach (var w in windows)
        {
            float edge = Mathf.Min(t - w.x, w.y - t);
            best = Mathf.Max(best, Mathf.SmoothStep(0, 1, (edge + .016f) / .024f));
        }
        return best;
    }

    // 開頭只聽見部分字詞。先跑到組員旁也不會跳過第一段感受或觸發換話題。
    internal IEnumerator Play(DB.Line[] lines, bool distant, float limit)
    {
        if (lines == null) yield break;
        foreach (var line in lines)
        {
            if (line == null || string.IsNullOrWhiteSpace(line.text)) continue;
            while (!DialogueManager.CanStartNewDialogue || PauseMenuManager.IsMenuOpen || Distance > limit)
                yield return null;
            bool partial = distant && !string.IsNullOrWhiteSpace(line.fragment);
            var text = DB.DisplayName(line.speaker) + "　" + (partial ? line.fragment : line.text);
            var pose = new DialogueLine { animTrigger = line.trigger };
            Pose(line.speaker, pose, true);
            AudioSource voice = speaking?.source;
            var duration = line.seconds > 0 ? line.seconds : Mathf.Clamp(.55f + line.text.Length * .135f, 1.7f, 5);
            var recording = line.voice;
            if (recording && voice)
            {
                duration = Mathf.Max(duration, recording.length + .12f);
                voice.clip = recording;
                voice.volume = 0;
                voice.Play();
            }
            ui.Subtitle(text);
            float elapsed = 0;
            bool suspended = false;
            float gain = 0;
            while (elapsed < duration)
            {
                bool hold = Time.timeScale <= 0 || PauseMenuManager.IsMenuOpen || DialogueManager.IsDialogueOpen ||
                            Distance > limit + 1.2f;
                if (hold != suspended)
                {
                    suspended = hold;
                    if (voice && recording)
                    {
                        if (hold) voice.Pause();
                        else voice.UnPause();
                    }
                    ui.Subtitle(hold ? null : text);
                    if (speaking?.actor)
                    {
                        if (hold) speaking.Listen();
                        else speaking.Pose(pose, true);
                    }
                }
                if (!hold)
                {
                    if (voice && recording)
                    {
                        float close = Mathf.InverseLerp(route.audible + 1.2f, route.clear, Distance);
                        float t = voice.isPlaying ? voice.time / Mathf.Max(.01f, recording.length) : 1;
                        float focus = partial ? Clarity(line.windows, t) : 1;
                        float level = Mathf.Lerp(.45f, 1, close) * Mathf.Lerp(.035f, 1, focus);
                        gain = Mathf.MoveTowards(gain, level, Time.deltaTime * 28);
                        voice.volume = route.volume * gain;
                        if (speaking.filter) speaking.filter.cutoffFrequency = Mathf.Lerp(450, Mathf.Lerp(2400, 18000, close), focus);
                    }
                    elapsed += Time.deltaTime;
                }
                yield return null;
            }
            Silence();
            yield return new WaitForSeconds(.17f);
        }
    }
}
