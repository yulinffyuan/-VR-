using System;
using UnityEngine;

// 只存資料，不保存場景物件或任何單局進度。
public sealed class ParanoidDialogueDatabase : ScriptableObject
{
    public enum Speaker
    {
        [InspectorName("內心獨白")] Thought, [InspectorName("我")] Player,
        [InspectorName("組員 A")] A, [InspectorName("組員 B")] B, [InspectorName("熟識的同學")] Friend
    }

    [Serializable]
    public sealed class Line
    {
        public string id;
        public Speaker speaker;
        [TextArea(1, 4)] public string text;
        public AudioClip voice;
        public string fragment;
        public Vector2[] windows;
        [Min(0)] public float seconds;
        public string trigger;
    }

    [Serializable]
    public sealed class Heartbeat
    {
        [InspectorName("單次心跳音效")] public AudioClip clip;
        [InspectorName("最遠距離（公尺）"), Min(1)] public float far = 12;
        [InspectorName("最近距離（公尺）"), Min(0)] public float near = 1;
        [InspectorName("最低 BPM"), Range(40, 180)] public float minBpm = 72;
        [InspectorName("最高 BPM"), Range(40, 180)] public float maxBpm = 128;
        [InspectorName("最大音量"), Range(0, 1)] public float volume = .75f;
        [InspectorName("加速秒數"), Min(.05f)] public float rise = 1.5f;
        [InspectorName("平復秒數"), Min(.05f)] public float fall = 5;
        [InspectorName("離開後維持秒數"), Min(0)] public float linger = 2;
        [InspectorName("遠處交談"), Range(0, 1.5f)] public float listening = .6f;
        [InspectorName("產生懷疑"), Range(0, 1.5f)] public float suspicious = 1;
        [InspectorName("嘗試交談"), Range(0, 1.5f)] public float retreat = 1.1f;
        [InspectorName("求助時"), Range(0, 1.5f)] public float seeking = .3f;
        [InspectorName("同學陪伴"), Range(0, 1.5f)] public float accompanied = .55f;
        [InspectorName("暗角脈動"), Range(0, .08f)] public float pulse = .018f;
        [InspectorName("基礎暗角"), Range(0, .6f)] public float vignette = .19f;
        [InspectorName("暗角增加量"), Range(0, .5f)] public float darken = .25f;
    }

    [Serializable]
    public sealed class Route
    {
        [InspectorName("組員 A 路徑")] public string a = "NPCS/gossip_girl";
        [InspectorName("組員 B 路徑")] public string b = "NPCS/gossip_girl2";
        [InspectorName("熟識同學路徑")] public string friend = "NPCS/wander_girl";
        [InspectorName("聽到交談距離"), Range(6, 16)] public float audible = 11;
        [InspectorName("清楚聽見距離"), Range(2, 5)] public float clear = 4;
        [InspectorName("組員音量"), Range(0, 1)] public float volume = .88f;
        [InspectorName("同學回頭距離（公尺）"), Range(0, 6)] public float notice = 3.5f;
        [InspectorName("靠近時注視秒數"), Range(0, 5)] public float glanceSeconds = 2f;
        [InspectorName("跟隨距離"), Range(.8f, 2)] public float follow = 1.4f;
        [InspectorName("最高跟隨速度"), Range(3, 12)] public float speed = 8;
        [InspectorName("選項標題")] public string question;
        [InspectorName("選擇陪伴")] public string yes;
        [InspectorName("選擇休息")] public string wait;
    }

    public Heartbeat heartbeat = new();
    public Route route = new();
    [InspectorName("01　入館")] public Line[] intro;
    [InspectorName("01　遠處的交談")] public Line[] distant;
    [InspectorName("01　聽見片段")] public Line[] suspect;
    [InspectorName("01　走近聽清楚")] public Line[] near;
    [InspectorName("01　主角的解讀")] public Line[] interpret;
    [InspectorName("02　第一次嘗試")] public Line[] attempt;
    [InspectorName("02　離開小組")] public Line[] leave;
    [InspectorName("02　尚未求助又靠近")] public Line[] retry;
    [InspectorName("03　向同學求助")] public Line[] seek;
    [InspectorName("03　請她陪伴")] public Line[] accept;
    [InspectorName("03　先休息")] public Line[] rest;
    [InspectorName("03　休息後再問")] public Line[] askAgain;
    [InspectorName("04　出發")] public Line[] together;
    [InspectorName("04　回程聽見的交談")] public Line[] returnChat;
    [InspectorName("04　再次接近")] public Line[] returnThought;
    [InspectorName("04　途中交談，每次抽一句")] public Line[] reassure;
    [InspectorName("05　抵達小組")] public Line[] ready;
    [InspectorName("05　主動加入，至此結束")] public Line[] join;

    public static string DisplayName(Speaker s) => s switch
    {
        Speaker.A => "組員 A", Speaker.B => "組員 B", Speaker.Player => "我",
        Speaker.Friend => "熟識的同學", _ => "內心獨白"
    };
}
