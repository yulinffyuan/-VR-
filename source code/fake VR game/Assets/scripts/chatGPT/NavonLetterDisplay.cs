using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 只建立一次字格。牆上逐字控制可見度，問卷背面共用同一個排列。
public sealed class NavonLetterDisplay
{
    [Serializable]
    public sealed class Settings
    {
        [Tooltip("展板中心的世界座標。正面朝本地 -Z。")]
        public Vector3 location;
        public float yaw;
        [Range(.7f,3)] public float width = 1.75f;
        public string letter = "s";
        [Tooltip("每一列以 1 放置字母，0 留白。上限 16 列、20 欄。")]
        public string[] pattern;
        [Range(.25f,3)] public float focusCells = .95f;
        [Range(0,.5f)] public float neighborStrength = .15f;
        [Range(.01f,.5f)] public float response = .11f;
        [Range(1,12)] public float viewDistance = 6;
        [Range(0,1)] public float reticleOpacity = .12f;
    }

    private readonly Settings config;
    private readonly List<TMP_Text> letters;
    private readonly Image paper;
    private readonly List<Vector2> centers = new();
    private readonly float cellWidth;
    private int chosen = -1;
    private float age;
    public Transform Board { get; }

    public NavonLetterDisplay(Settings settings, TMP_FontAsset font, string prompt,
        Action<InteractableObject> interact)
    {
        config = settings;
        var go = new GameObject("椎名｜教室外展板",typeof(RectTransform),typeof(Canvas),typeof(BoxCollider),typeof(InteractableObject));
        go.layer = LayerMask.NameToLayer("Interactable");
        var rect = (RectTransform)go.transform;
        Board = rect;
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        rect.sizeDelta = new Vector2(960,800);
        rect.SetPositionAndRotation(settings.location, Quaternion.Euler(0,settings.yaw,0));
        rect.localScale = Vector3.one * (settings.width/960f);
        go.GetComponent<BoxCollider>().size = new Vector3(960,800,10);
        var target = go.GetComponent<InteractableObject>();
        target.defaultPrompt = prompt;
        target.RuntimeInteraction = interact;
        paper = ExhibitionSurveyPanel.Box(rect,"Paper",new Color32(212,209,201,255),960,800,0,0);
        letters = PlaceLetters(paper.rectTransform,font,settings,840,685,centers);
        cellWidth = Pitch(settings.pattern,840,685,out _,out _);
        foreach (var l in letters) l.alpha = 0;
    }

    private static float Pitch(string[] rows,float width,float height,out int h,out int w)
    {
        if (rows == null || rows.Length == 0) { h = w = 3; return Mathf.Min(width,height)/3; }
        h = Mathf.Min(16,rows.Length);
        w = 1;
        for (int i=0;i<h;i++) w = Mathf.Max(w,Mathf.Min(20,rows[i]?.Length ?? 0));
        return Mathf.Min(width/w,height/h);
    }

    internal static List<TMP_Text> PlaceLetters(RectTransform parent, TMP_FontAsset font,
        Settings config,float width,float height,List<Vector2> positions=null)
    {
        var cells = new List<TMP_Text>();
        string[] rows = config.pattern;
        if (rows == null || rows.Length == 0) rows = new[] { "101","111","101" };
        float pitch = Pitch(rows,width,height,out int h,out int w);
        for(int y=0;y<h;y++)
        {
            string row = rows[y] ?? "";
            for(int x=0;x<Mathf.Min(w,row.Length);x++)
            {
                if (row[x]!='1') continue;
                Vector2 center = new Vector2(x-(w-1)*.5f,(h-1)*.5f-y)*pitch;
                positions?.Add(center);
                var letter = ExhibitionSurveyPanel.Label(parent,font,config.letter,pitch*1.06f,
                    ExhibitionSurveyPanel.Navy,pitch,pitch,center.x,center.y);
                cells.Add(letter);
            }
        }
        return cells;
    }

    private bool Hit(SimultanagnosiaController vision,out Vector2 point)
    {
        var eye = vision.view.transform;
        Vector3 origin = eye.position;
        var right = GameModeManager.Instance ? GameModeManager.Instance.RightEyeCamera : null;
        if (right && right.isActiveAndEnabled) origin = (origin + right.transform.position)*.5f;
        point = default;
        if (Vector3.Dot(eye.forward, Board.forward) < .08f) return false;
        if (!Physics.Raycast(origin,eye.forward,out var hit,config.viewDistance,~0,QueryTriggerInteraction.Ignore)
            || hit.transform != Board) return false;
        // 以展板自身的右方與上方換算到字格，避開微小 Canvas 縮放的反矩陣誤差。
        Vector3 offset = hit.point - Board.position;
        point = new Vector2(Vector3.Dot(offset,Board.right), Vector3.Dot(offset,Board.up)) * (960f/config.width);
        return true;
    }

    internal bool CanRead(SimultanagnosiaController vision) => Hit(vision,out _);

    internal bool Refresh(SimultanagnosiaController vision)
    {
        bool hit = Hit(vision,out var p);
        float pitch = cellWidth;
        float best = pitch*pitch*config.focusCells*config.focusCells;
        int index = -1;
        if (hit)
            for (int i=0;i<letters.Count;i++)
            {
                float d = (centers[i]-p).sqrMagnitude;
                if (i==chosen) d *= .86f;
                if (d>best) continue;
                index=i;
                best=d;
            }
        if (chosen != index) { chosen=index; age=0; }
        age += Time.deltaTime;
        bool reveal = chosen >= 0 && age >= Mathf.Min(vision.focusDelay,.22f) && vision.FocusWeight<.1f;
        float delta = Time.deltaTime / Mathf.Max(.01f,config.response);
        for (int i=0;i<letters.Count;i++)
        {
            var l = letters[i];
            float a = 0;
            if (reveal)
            {
                float d = (centers[i]-centers[chosen]).magnitude;
                a = i==chosen ? 1 : config.neighborStrength*Mathf.Clamp01(2-d/pitch);
            }
            if (l.alpha != a) l.alpha = Mathf.MoveTowards(l.alpha,a,delta);
        }
        paper.color = Color.Lerp(paper.color,hit ? new Color32(255,249,236,255) : new Color32(207,204,196,255),delta);
        return hit;
    }
}
