using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 所有速度與淡出均在世界中計算一次，分屏時兩眼只各自投影及判斷遮擋。
[DisallowMultipleComponent, DefaultExecutionOrder(1600)]
public sealed class RiddochModeController : MonoBehaviour
{
    public const int Mode = 11;
    internal static RiddochModeController Active { get; private set; }

    [Serializable]
    public sealed class Actor
    {
        public Transform target;
        [Range(0, 3)] public float sensitivity = 1;
        [Range(0, 2)] public float body = 1, hands = 1, feet = 1;
        [Range(.25f, 3)] public float size = 1;
    }

    [Header("全視野｜灰階與柔焦")]
    public Color background = new Color32(32,33,36,255);
    public Color motionColor = new Color32(203,205,208,255);
    [Range(0, 1)] public float brightness = .75f;
    [Range(0, 1)] public float softness = .65f;
    [Range(0, 1)] public float colorRetention;
    [Range(.125f, .5f)] public float maskScale = .25f;
    [Header("顯影｜下列曲線為展演參數，非臨床判定標準")]
    [Tooltip("橫軸為每秒移動的視角度數，縱軸為顯影強度。")]
    public AnimationCurve speedResponse = new AnimationCurve(new Keyframe(0,0), new Keyframe(1,0),
        new Keyframe(3,.05f), new Keyframe(5,.2f), new Keyframe(10,.55f),
        new Keyframe(15,.8f), new Keyframe(20,1));
    [Range(0, 6)] public float contrastSensitivity = 2;
    [Range(0, 1)] public float contrastFloor = .18f;
    [Range(0, 4)] public float expansionWeight = 1;
    [Range(.01f, .5f)] public float fadeIn = .08f;
    [Range(.02f, 1)] public float fadeOut = .3f;
    [Range(.4f, 3)] public float blobSize = 1;
    [Header("導航輔助｜僅顯示近距離的柔和明暗變化")]
    [Range(0, .1f)] public float rotationInfluence;
    [Range(0, .4f)] public float walkingInfluence = .12f;
    [Range(0, .4f)] public float sideInfluence = .15f;
    [Range(0, .4f)] public float sprintInfluence = .18f;
    [Range(0, .2f)] public float proximityHint = .04f;
    [Range(.25f, 2)] public float warningDistance = .75f;
    [Header("動態來源｜0 可關閉個別來源")]
    [Range(0, 2)] public float limbIntensity = 1;
    [Range(0, 2)] public float ballIntensity = 1;
    [Range(0, 2)] public float stripeIntensity = .7f;
    [Range(0, 2)] public float flowIntensity = .55f;
    public Actor[] actors = Array.Empty<Actor>();
    public KineticStripeDisplay stripes;
    public Renderer flowPanel;
    public Transform playerRoot;
    public Camera view;

    private enum Part { Body, Hand, Foot, Ball }
    private sealed class Point
    {
        internal Transform node;
        internal Actor actor;
        internal Part part;
        internal Vector3 previous;
        internal float radius, value;
        internal bool valid;
    }

    private readonly List<Point> points = new();
    private readonly List<Renderer> hidden = new();
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector4> shapes = new();
    private readonly List<Color> signals = new();
    private readonly List<int> indices = new();
    private Vector3 previousPlayer;
    private Quaternion previousView;
    private int previousStripe;
    private float stripeSignal, flowSignal, stripeTime, stripeOffset;
    private Renderer stripePanel;
    internal Mesh Mask { get; private set; }
    internal float Navigation { get; private set; }

    internal bool Observes(Camera camera)
    {
        return camera == view || (GameModeManager.Instance && camera == GameModeManager.Instance.RightEyeCamera);
    }

    private void OnEnable()
    {
        if (!view || !playerRoot || PlayerPrefs.GetInt("SelectedDefect", 0) != Mode)
        {
            enabled = false;
            return;
        }
        Active = this;
        previousPlayer = playerRoot.position;
        previousView = view.transform.rotation;
        Navigation = stripeSignal = flowSignal = stripeTime = stripeOffset = 0;
        stripePanel = stripes ? stripes.GetComponent<Renderer>() : null;
        previousStripe = stripes ? stripes.CurrentFrameIndex : 0;
        Mask = new Mesh { name = "Riddoch motion sources" };
        Mask.MarkDynamic();
        foreach (var a in actors)
        {
            if (a == null || !a.target) continue;
            var rig = a.target.GetComponentInChildren<Animator>(true);
            if (!rig || !rig.isHuman)
            {
                Add(a, a.target, Part.Body, .32f);
                continue;
            }
            Add(a, rig.GetBoneTransform(HumanBodyBones.Head), Part.Body, .15f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.Chest) ?? rig.GetBoneTransform(HumanBodyBones.Spine), Part.Body, .24f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.Hips), Part.Body, .22f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.LeftLowerArm), Part.Hand, .11f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.RightLowerArm), Part.Hand, .11f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.LeftHand), Part.Hand, .10f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.RightHand), Part.Hand, .10f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg), Part.Foot, .13f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.RightLowerLeg), Part.Foot, .13f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.LeftFoot), Part.Foot, .11f);
            Add(a, rig.GetBoneTransform(HumanBodyBones.RightFoot), Part.Foot, .11f);
        }
        // 合成在透明階段之前。隱藏展館中的透明畫作等，保留 CanvasRenderer 與雙眼字幕。
        var materials = new List<Material>();
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.forceRenderingOff || r.GetComponentInParent<Canvas>(true)) continue;
            r.GetSharedMaterials(materials);
            bool transparent = r is SpriteRenderer;
            foreach (var mat in materials)
                if (mat && mat.renderQueue > (int)RenderQueue.GeometryLast) transparent = true;
            if (!transparent) continue;
            r.forceRenderingOff = true;
            hidden.Add(r);
        }
        foreach (var ball in FindObjectsByType<ThrownBall>(FindObjectsSortMode.None))
            if (ball.IsFlying) TrackBall(ball.transform);
    }

    private void Add(Actor actor, Transform node, Part part, float radius)
    {
        if (node) points.Add(new Point { actor = actor, node = node, part = part, radius = radius });
    }

    internal void TrackBall(Transform ball)
    {
        foreach (var p in points) if (p.node == ball) return;
        Add(null, ball, Part.Ball, Mathf.Abs(ball.lossyScale.x) * .5f);
        var point = points[points.Count - 1];
        point.previous = ball.position;
        point.valid = true;
        foreach (var trail in ball.GetComponentsInChildren<TrailRenderer>(true))
        {
            if (trail.forceRenderingOff) continue;
            hidden.Add(trail);
            trail.forceRenderingOff = true;
        }
    }

    private void LateUpdate()
    {
        if (!view || !playerRoot || Time.deltaTime <= 0) return;
        float dt = Time.deltaTime;
        Vector3 velocity = (playerRoot.position - previousPlayer) / dt;
        float yaw = Quaternion.Angle(previousView, view.transform.rotation) / dt;
        previousPlayer = playerRoot.position;
        previousView = view.transform.rotation;
        float speed = velocity.magnitude;
        float lateral = Mathf.Abs(Vector3.Dot(velocity.normalized, view.transform.right));
        float walk = Mathf.Lerp(walkingInfluence, sideInfluence, lateral) * Mathf.Clamp01(speed / 2);
        float nav = Mathf.Lerp(walk, sprintInfluence, Mathf.InverseLerp(3, 6, speed));
        Navigation = Mathf.MoveTowards(Navigation, Mathf.Max(nav, rotationInfluence * Mathf.Clamp01(yaw / 100)), dt);
        vertices.Clear(); shapes.Clear(); signals.Clear(); indices.Clear();
        Vector3 eye = view.transform.position;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            var p = points[i];
            if (!p.node) { points.RemoveAt(i); continue; }
            if (!p.node.gameObject.activeInHierarchy)
            {
                p.value = 0; p.valid = false; continue;
            }
            Vector3 pos = p.node.position;
            var a = p.actor;
            float strength = p.part switch
            {
                Part.Hand => a.hands * limbIntensity,
                Part.Foot => a.feet * limbIntensity,
                Part.Body => a.body,
                _ => ballIntensity
            };
            Vector3 to = pos - eye;
            // 前後位置都以本幀眼睛為原點。消除轉頭、走路與分屏眼距造成的假運動。
            Vector3 from = p.previous - eye;
            float response = 0;
            if (p.valid && (pos - p.previous).sqrMagnitude > 1e-10f)
            {
                // 小角度時避免 acos 的浮點誤差令緩慢移動的骨骼忽明忽暗。
                float angle = Mathf.Atan2(Vector3.Cross(from, to).magnitude,
                    Vector3.Dot(from, to)) * Mathf.Rad2Deg;
                float growth = Mathf.Max(0, Mathf.Atan2(p.radius, to.magnitude) -
                    Mathf.Atan2(p.radius, from.magnitude)) * (2 * Mathf.Rad2Deg);
                float degrees = Mathf.Max(angle, growth * expansionWeight) / dt;
                response = strength * speedResponse.Evaluate(degrees * (a?.sensitivity ?? 1));
            }
            p.previous = pos;
            p.valid = true;
            Smooth(ref p.value, response, dt);
            if (p.value > .001f)
                Emit(pos, p.radius, p.radius * (a?.size ?? 1), p.value);
        }
        SampleDisplays(dt);
        Mask.Clear(false);
        if (vertices.Count == 0) return;
        Mask.SetVertices(vertices);
        Mask.SetUVs(0, shapes);
        Mask.SetColors(signals);
        Mask.SetTriangles(indices, 0, false);
        Mask.bounds = new Bounds(eye, Vector3.one * (view.farClipPlane * 2));
    }

    private void Smooth(ref float value, float target, float dt)
    {
        value = Mathf.MoveTowards(value, Mathf.Clamp01(target), dt / Mathf.Max(.01f, target > value ? fadeIn : fadeOut));
    }

    // 面板的幾何本身靜止，使用實際播放狀態驅動低頻遮罩。
    private void SampleDisplays(float dt)
    {
        if (stripes && stripePanel && stripes.isActiveAndEnabled && stripePanel.enabled)
        {
            int frame = stripes.CurrentFrameIndex;
            if (stripes.IsPaused) stripeTime = 0;
            else if (previousStripe != frame) stripeTime = stripes.FrameDurationSeconds * 1.5f;
            else stripeTime = Mathf.Max(0, stripeTime - dt);
            previousStripe = frame;
            // 連續播放時讓灰影平移，避免每次換幀都重新閃亮。
            Smooth(ref stripeSignal, stripeTime > 0 ? stripes.gratingContrast * stripeIntensity : 0, dt);
            stripeOffset = Mathf.MoveTowards(stripeOffset, Mathf.Sin(frame * 1.57f) * .35f, dt * 2);
            Panel(stripePanel, stripeSignal, stripeOffset);
        }
        else stripeSignal = stripeTime = 0;
        if (flowPanel && flowPanel.enabled && flowPanel.gameObject.activeInHierarchy && flowPanel.sharedMaterial)
        {
            var mat = flowPanel.sharedMaterial;
            float rate = mat.GetFloat("_FlowSpeed");
            float pulse = Mathf.Abs(Mathf.Cos(Time.time * rate * 2 * Mathf.PI));
            Smooth(ref flowSignal, flowIntensity * mat.GetFloat("_FlowIntensity") * Mathf.Clamp01(rate * 2) * pulse, dt);
            Panel(flowPanel, flowSignal, 0);
        }
    }

    private void Panel(Renderer panel, float strength, float offset)
    {
        if (strength <= .001f) return;
        var t = panel.transform;
        float sign = Vector3.Dot(view.transform.position - panel.bounds.center, t.right) < 0 ? -1 : 1;
        var center = panel.bounds.center + t.right * (sign * Mathf.Abs(t.lossyScale.x) * .5f);
        float width = Mathf.Abs(t.lossyScale.z);
        for (int n = -1; n <= 1; n++)
            Emit(center + t.forward * ((n + offset) * width * .22f), .05f, width * .12f, strength, true);
    }

    private void Emit(Vector3 center, float radius, float size, float strength, bool panel = false)
    {
        int first = vertices.Count;
        float extent = size * blobSize * Mathf.Lerp(1.05f, 2.3f, softness);
        for (int i = 0; i < 4; i++)
        {
            vertices.Add(center);
            shapes.Add(new Vector4((i & 1) == 0 ? -1 : 1, i < 2 ? -1 : 1, extent, radius));
            signals.Add(new Color(strength, panel ? 1 : 0, 0, 1));
        }
        indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
        indices.Add(first + 2); indices.Add(first + 1); indices.Add(first + 3);
    }

    private void OnDisable()
    {
        if (Active == this) Active = null;
        foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
        hidden.Clear();
        points.Clear();
        if (Mask) Destroy(Mask);
        Mask = null;
    }
}
