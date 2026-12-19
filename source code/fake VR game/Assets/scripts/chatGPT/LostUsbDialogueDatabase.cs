using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Tasks/Lost USB Dialogue")]
public sealed class LostUsbDialogueDatabase : ScriptableObject
{
    // 數值存放在對話資產內，新增來源時保留原值。
    public enum Sound
    {
        [InspectorName("無預設音檔")] None = 0,
        [InspectorName("櫃檯 · 打招呼")] Greeting = 1,
        [InspectorName("櫃檯 · 展覽")] Exhibition = 2,
        [InspectorName("櫃檯 · 委託")] Request = 3,
        [InspectorName("姓名 · 首次指示＋重疊")] Instruction = 4,
        [InspectorName("姓名 · 清楚確認")] Confirmation = 5,
        [InspectorName("櫃檯 · 答應寫下來")] WriteReply = 6,
        [InspectorName("櫃檯 · 道謝")] Thanks = 7,
        [InspectorName("音效 · 抽屜")] Drawer = 8,
        [InspectorName("音效 · 翻紙")] Paper = 9,
        [InspectorName("音效 · 書寫")] Writing = 10,
        [InspectorName("音效 · 取得物品")] Pickup = 11
    }

    public enum ClerkAnimation
    {
        [InspectorName("無動畫")] None = 0,
        [InspectorName("說話 1 · IsTalking")] IsTalking = 1,
        [InspectorName("說話 2 · IsTalking2")] IsTalking2 = 2,
        [InspectorName("思考 · thinking")] Thinking = 3
    }

    [Serializable]
    public sealed class Entry
    {
        public string speakerName = "內心獨白";
        [TextArea(2, 6)] public string content;
        public Sound sound;
        public AudioClip voiceClip;
        [UnityEngine.Serialization.FormerlySerializedAs("animateClerk")]
        public ClerkAnimation clerkAnimation;
        public bool onlyIfVisited;
        public bool replaceWithPhrase;

        internal string AnimationTrigger => clerkAnimation switch
        {
            ClerkAnimation.IsTalking => "IsTalking",
            ClerkAnimation.IsTalking2 => "IsTalking2",
            ClerkAnimation.Thinking => "thinking",
            _ => string.Empty
        };

        internal AudioClip ResolveClip(StudentNameDatabase voices, StudentNameDatabase.Student actual)
        {
            // 兩次確認都依本局的正確同學取音。共用句本身沒有姓名，不能當成完整配音。
            if (sound == Sound.Confirmation)
            {
                if (voiceClip && voiceClip != voices.confirmationTemplate) return voiceClip;
                if (actual.confirmationClip && actual.confirmationClip != voices.confirmationTemplate)
                    return actual.confirmationClip;
                return actual.overlapNameClip;
            }
            if (voiceClip) return voiceClip;
            return sound switch
            {
                Sound.Greeting => voices.greeting,
                Sound.Exhibition => voices.exhibition,
                Sound.Request => voices.request,
                Sound.Instruction => actual.instructionClip,
                Sound.WriteReply => voices.writeReply,
                Sound.Thanks => voices.thanks,
                Sound.Drawer => voices.drawer,
                Sound.Paper => voices.paper,
                Sound.Writing => voices.writing,
                Sound.Pickup => voices.pickup,
                _ => null
            };
        }
    }

    [Serializable]
    public sealed class Fragment
    {
        public string text;
        [Min(0)] public int order;
    }

    [Serializable]
    public sealed class Drift
    {
        public bool enabled = true;
        [Range(0, 120)] public float minSpeed = 14;
        [Range(0, 120)] public float maxSpeed = 26;
        [Range(0, 12)] public float maxTilt = 3;
        [Range(6, 50)] public float gap = 16;
        [Range(50, 100)] public float widthPercent = 100;
        [Range(50, 100)] public float heightPercent = 100;
        public bool freezeOnFocus = true;
        public bool slowDown = true;
        [Range(0, 100)] public float finalSpeedPercent = 36;
    }

    [Serializable]
    public sealed class Round
    {
        public Drift drift = new();
        [TextArea(1, 3)] public string intent;
        public List<Fragment> fragments = new();
        public List<string> alternatives = new();
    }

    [Serializable]
    public sealed class Guidance
    {
        public Entry question = new() { speakerName = "櫃檯女孩" };
        public Round reply = new() { drift = new Drift { minSpeed = 3, maxSpeed = 7, maxTilt = 1 } };
        public string alreadySaid;
    }

    [Serializable]
    public sealed class Puzzle
    {
        public bool enabled;
        public List<Entry> before = new();
        public Round main = new();
        public List<Guidance> help = new();
    }

    public Puzzle acceptPuzzle = new();
    public Puzzle confirmPuzzle = new();
    public Puzzle returnPuzzle = new();
    public List<Entry> intro = new();
    public List<Entry> deskBefore = new();
    public List<Entry> counterReminder = new();
    public List<Entry> earlyOther = new();
    public List<Entry> wrongSearch = new();
    public List<Entry> beforeConfirm = new();
    public List<Entry> confirm = new();
    public List<Entry> repeatConfirm = new();
    public List<Entry> sameDesk = new();
    public List<Entry> otherDesk = new();
    public List<Entry> noteReminder = new();
    public List<Entry> found = new();
    public List<Entry> afterPickup = new();
    public List<Entry> handover = new();
    public List<Entry> debrief = new();
    public List<Entry> completedCounter = new();
    public List<Entry> completedDesk = new();
}
