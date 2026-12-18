using UnityEngine;

[CreateAssetMenu(menuName = "Tasks/Lost USB Voices")]
public sealed class StudentNameDatabase : ScriptableObject
{
    [System.Serializable]
    public class Student
    {
        public string fullName;
        [Tooltip("櫃檯女孩：就在○○的座位上，拜託你了！")]
        public AudioClip instructionClip;
        [Min(0f), Tooltip("從這段指示開始到姓名第一個字的秒數")]
        public float nameStartSeconds = 0.45f;
        [Tooltip("第二個聲音，只念這位同學的名字。")]
        public AudioClip overlapNameClip;
        [Tooltip("櫃檯女孩：是○○的座位喔。")]
        public AudioClip confirmationClip;
    }

    [Header("對話文字（雙擊資產可編輯）")]
    public LostUsbDialogueDatabase dialogues;

    [Header("每局抽兩個不同名字，分別用於實際指示和聽見的名字")]
    public Student[] students;
    [Tooltip("其餘座位的姓名池。請保留足夠的不重複姓名，這些名字不需要錄音。")]
    public string[] otherStudents;
    [Header("重疊期間的相對音量")]
    [Range(0f, 1f)] public float clerkGain = 0.32f;
    [Tooltip("兩軌增益總和以 1 為上限。若需要調高第二個聲音，請一併降低 Clerk Gain。")]
    [Range(0f, 1f)] public float overlapGain = 0.68f;

    [Header("首次委託的姓名字幕重疊")]
    [Range(0f, 1f), Tooltip("櫃檯女孩說出的名字疊在字幕上的不透明度。設為 0 可關閉字幕重疊，不影響語音。")]
    public float nameOverlayOpacity = 0.58f;
    [Min(0.1f), Tooltip("沒掛齊配音時，兩個名字重疊的秒數。有配音時依第二個聲音的播放進度。")]
    public float silentOverlapSeconds = 1.15f;

    [Header("櫃檯女孩共用台詞")]
    public AudioClip greeting;
    public AudioClip exhibition;
    public AudioClip request;
    public AudioClip writeReply;
    public AudioClip thanks;
    [Header("選填音效")]
    public AudioClip drawer;
    public AudioClip paper;
    public AudioClip writing;
    public AudioClip pickup;
}
