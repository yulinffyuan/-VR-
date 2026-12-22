using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// 複用教室實際生成的課桌。以椅子朝向桌面的方向定義左右，與玩家視角無關。
public sealed class SurveySeats
{
    [Serializable]
    public sealed class Settings
    {
        [Tooltip("朝窗戶的世界方向。優先選這一側的課桌。")]
        public Vector3 towardWindows = Vector3.forward;
        [Range(5,9)] public int count = 6;
        [Tooltip("0 每次重抽，其他數值可固定洗牌順序供測試。")]
        public int seed;
        [Range(.01f,1)] public float observationSeconds = .12f;
        [Range(1,5)] public float observationRange = 3.5f;
        [Range(.3f,.55f)] public float separation = .43f;
        [Range(.8f,1.7f)] public float penScale = 1.23f;
        public GameObject stationerySource;
        public Material redCover, greenCover;
    }
    public enum Match { Incomplete, Yes, Side, Pen, Book, Missing }

    private sealed class Seat
    {
        internal InteractableObject desk;
        internal Transform book, pen;
        internal float bookTime, penTime;
        internal Match match;
    }

    private readonly List<Seat> seats = new();
    private readonly List<InteractableObject> others = new();
    private readonly List<GameObject> hidden = new();
    private readonly Settings config;
    private readonly string prompt;
    private readonly Action<InteractableObject> handler;
    private readonly ClassroomDeskRandomizer classroom;

    internal SurveySeats(ClassroomDeskRandomizer classroom,Settings settings,string prompt,
        Action<InteractableObject> interact)
    {
        this.classroom=classroom;
        this.prompt=prompt;
        handler=interact;
        config=settings;
        var pool=new List<InteractableObject>();
        foreach (Transform t in classroom.transform)
        {
            if (!t.gameObject.activeInHierarchy || !t.TryGetComponent(out InteractableObject desk) ||
                !desk.isInteractable) continue;
            others.Add(desk);
        }
        // Destroy 在這一幀結束後才移除預覽桌。只從本輪生成清單選取，避免抽到即將被刪除的桌子。
        foreach (var current in classroom.DistractorDesks)
        {
            if (!current || !current.TryGetComponent(out InteractableObject desk) || !desk.isInteractable) continue;
            if (current.transform.Find("Table08") && current.transform.Find("Chair02")) pool.Add(desk);
        }
        var dir=Vector3.ProjectOnPlane(settings.towardWindows,Vector3.up).normalized;
        pool.Sort((a,b)=>Vector3.Dot(b.transform.position,dir).CompareTo(Vector3.Dot(a.transform.position,dir)));
        int n=Mathf.Min(pool.Count,settings.count);
        var src=settings.stationerySource ? settings.stationerySource.transform : null;
        var blue=src ? src.Find("SpiralNotebook") : null;
        var red=src ? src.Find("PenRed") : null;
        var green=classroom.targetDeskPrefab ? classroom.targetDeskPrefab.transform.Find("Highlighter pen green") : null;
        if (!blue || !red || !green || n<1)
        {
            Debug.LogError("問卷任務缺少靠窗課桌、筆記本、紅筆或綠色螢光筆。",classroom);
            return;
        }
        var rng=settings.seed==0 ? new System.Random() : new System.Random(settings.seed);
        for (int i=n-1;i>0;i--)
        {
            int j=rng.Next(i+1);
            (pool[i],pool[j])=(pool[j],pool[i]);
        }
        for(int i=0;i<n;i++)
        {
            var desk=pool[i];
            var t=desk.transform;
            others.Remove(desk);
            foreach (Transform item in t)
            {
                if (!item.gameObject.activeSelf || item.name=="Table08" || item.name=="Chair02" ||
                    item.name.Contains("bag") || item.name.Contains("backpack") || item.name.Contains("Waypoint")) continue;
                if (item.GetComponentInChildren<Renderer>()) hidden.Add(item.gameObject);
            }
            Bounds table=BoundsOf(t.Find("Table08"));
            var top=new Vector3(table.center.x,table.max.y+.004f,table.center.z);
            Vector3 forward=Vector3.ProjectOnPlane(top-BoundsOf(t.Find("Chair02")).center,Vector3.up).normalized;
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            var seat=new Seat { desk=desk, match=i switch
            {
                0=>Match.Yes, 1=>Match.Side, 2=>Match.Pen, 3=>Match.Book, 4=>Match.Missing, 5=>Match.Book,
                _=> (Match)rng.Next((int)Match.Side,(int)Match.Missing+1)
            }};
            float side=seat.match==Match.Side ? -1 : 1;
            seat.book=Place(blue,t,top-right*(side*settings.separation*.31f),1);
            if (seat.match==Match.Book)
            {
                var color=i==5 ? settings.greenCover : settings.redCover;
                foreach (var r in seat.book.GetComponentsInChildren<Renderer>())
                    if (r.name.Contains("Cover") && color) r.sharedMaterial=color;
            }
            if(seat.match!=Match.Missing)
                seat.pen=Place(seat.match==Match.Pen ? green : red,t,top+right*(side*settings.separation*.69f),settings.penScale);
            seats.Add(seat);
        }
        // 原本的隨機桌組也可能有藍本和紅筆，排除候選範圍外的重複答案。
        foreach (var desk in others)
        {
            var pen=desk.transform.Find("PenRed");
            if (pen && pen.gameObject.activeSelf) hidden.Add(pen.gameObject);
        }
    }

    private static Bounds BoundsOf(Transform t)
    {
        var parts=t.GetComponentsInChildren<Renderer>(true);
        var bounds=parts.Length>0 ? parts[0].bounds : new Bounds(t.position,Vector3.zero);
        foreach (var r in parts) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    private static Transform Place(Transform prefab,Transform desk,Vector3 location,float scale)
    {
        var t=Object.Instantiate(prefab,desk,false);
        t.name="Survey_"+prefab.name;
        t.localScale*=scale;
        t.gameObject.SetActive(true);
        foreach (var part in t.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=desk.gameObject.layer;
        var bounds=BoundsOf(t);
        t.position+=location-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        var marker=t.gameObject.AddComponent<SimultanagnosiaTarget>();
        marker.role=SimultanagnosiaTarget.Role.Detail;
        return t;
    }

    internal void Bind()
    {
        foreach (var old in hidden) if (old) old.SetActive(false);
        foreach (var d in others) if (d) d.SetInteractable(false);
        foreach (var s in seats)
        {
            s.book.gameObject.SetActive(true);
            if (s.pen) s.pen.gameObject.SetActive(true);
            s.desk.RuntimeInteraction=handler;
            s.desk.SetRuntimePrompt(prompt);
        }
        SimultanagnosiaController.RequestRefresh();
    }

    internal void EnableSearch(bool searching)
    {
        foreach (var s in seats) if (s.desk) s.desk.SetInteractable(searching);
    }

    internal void Unbind()
    {
        foreach (var old in hidden) if (old) old.SetActive(true);
        foreach (var d in others) if (d) d.SetInteractable(true);
        foreach (var s in seats)
        {
            if (s.book) s.book.gameObject.SetActive(false);
            if (s.pen) s.pen.gameObject.SetActive(false);
            if (!s.desk || s.desk.RuntimeInteraction!=handler) continue;
            s.desk.SetInteractable(true);
            s.desk.RuntimeInteraction=null;
            s.desk.SetRuntimePrompt(null);
        }
        SimultanagnosiaController.RequestRefresh();
    }

    internal bool Inside(Vector3 position)
    {
        var p=classroom.transform.InverseTransformPoint(position);
        return Mathf.Abs(p.x)<classroom.roomAreaSize.x*.5f && Mathf.Abs(p.z)<classroom.roomAreaSize.y*.5f;
    }

    internal void Observe(SimultanagnosiaController vision)
    {
        var t=vision.CurrentTarget;
        if (!t || vision.FocusWeight<.7f || Vector3.Distance(vision.view.transform.position,t.position)>config.observationRange) return;
        foreach (var seat in seats)
        {
            if (seat.book==t) seat.bookTime+=Time.deltaTime;
            if (seat.pen==t) seat.penTime+=Time.deltaTime;
        }
    }

    internal Match Check(InteractableObject desk)
    {
        foreach (var s in seats)
        {
            if (s.desk!=desk) continue;
            if (s.bookTime<config.observationSeconds || (s.pen && s.penTime<config.observationSeconds)) return Match.Incomplete;
            return s.match;
        }
        return Match.Incomplete;
    }
}
