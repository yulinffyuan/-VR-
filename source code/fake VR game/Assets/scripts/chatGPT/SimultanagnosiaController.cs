using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 兩眼共用頭部朝向選到的物件。只有遮罩投影與深度判斷分眼執行。
[DefaultExecutionOrder(1650), DisallowMultipleComponent]
public sealed class SimultanagnosiaController : MonoBehaviour
{
    public const int Mode = 12;
    internal static SimultanagnosiaController Active { get; private set; }
    [Header("注意力切換｜時間為展演設定，單位為秒")]
    [Range(0, 1.5f)] public float focusDelay = .35f;
    [Range(0, 10), Tooltip("離開準心仍可選取的視角半徑（度）")] public float focusRadius = 2.5f;
    [Range(2, 80)] public float focusDistance = 30;
    [Range(0, 1.5f)] public float focusRetention = .30f;
    [Range(.01f, 1)] public float fadeIn = .25f, fadeOut = .20f;
    [Range(5, 60)] public int detectionHz = 24;
    [Header("局部擷取｜優先注意文具與活動中的物件")]
    [Range(0, 1)] public float localCapture = .8f;
    [Range(0, 1), Tooltip("只影響準心附近的候選物，不強制移動視角。")] public float motionAttraction = .25f;
    [Range(.05f, 1)] public float detailSize = .42f;
    [Header("周邊環境｜背景、輪廓與近距離方向提示")]
    public Color backgroundColor = new Color32(222, 219, 209, 255);
    [Range(0, 1)] public float backgroundVisibility = .045f;
    [Range(0, .8f)] public float environmentContrast = .13f;
    [Range(0, 12)] public float peripheralBlur = 4;
    [Range(0, .55f)] public float navigationAssistance = .14f;
    [Range(.25f, 1)] public float maskResolution = .5f;
    [Range(0, .1f)] public float depthTolerance = .012f;
    [Header("場景連結｜同一角色的身體、衣物與頭髮一起呈現")]
    public Camera view;
    public Transform playerRoot;
    public Transform[] characters;
    [Tooltip("額外指定整組選取的模型，例如多部分的雕像。")]
    public Transform[] groupedObjects;
    [Tooltip("建築結構只保留背景線索。")]
    public Transform[] environment;
    [Tooltip("材質本身會移動的展品。")]
    public Transform[] movingDisplays;
    public Transform CurrentTarget => Focus?.root;
    public float FocusWeight => Mathf.SmoothStep(0, 1, weight);

    internal sealed class Group
    {
        internal Transform root;
        internal readonly List<Part> parts = new();
        internal bool character, animated;
        internal SimultanagnosiaTarget tag;
        internal Vector3 previous;
        internal float movement;
    }

    internal struct Part
    {
        internal Renderer renderer;
        internal int submeshes;
    }

    private struct Transparent
    {
        internal Renderer renderer;
        internal Group group;
        internal SpriteRenderer sprite;
        internal Color color;
    }

    internal Group Focus { get; private set; }
    private Group candidate, requested;
    private readonly List<Group> objects = new();
    private readonly List<Transparent> lateDraws = new();
    private readonly Dictionary<Transform,Group> groups = new();
    private readonly List<Material> materials = new();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private float weight, candidateTime, awayTime, nextScan, lastScan;
    private bool dirty;
    private Camera Right => GameModeManager.Instance ? GameModeManager.Instance.RightEyeCamera : null;
    internal bool Observes(Camera camera) => camera == view || camera == Right;

    internal static void RequestRefresh()
    {
        if (Active) Active.dirty = true;
    }

    private void OnEnable()
    {
        if (!view || PlayerPrefs.GetInt("SelectedDefect", 0) != Mode)
        {
            enabled = false;
            return;
        }
        Active = this;
        dirty = true;
    }

    private void OnDisable()
    {
        if (Active == this) Active = null;
        Release();
    }

    private void Release()
    {
        foreach (var part in lateDraws)
        {
            if (!part.renderer) continue;
            part.renderer.forceRenderingOff = false;
            if (part.sprite) part.sprite.color = part.color;
        }
        lateDraws.Clear();
        groups.Clear();
        objects.Clear();
        Focus = requested = candidate = null;
        candidateTime = awayTime = weight = nextScan = 0;
    }

    private static bool Listed(Transform t, Transform[] list) =>
        list != null && System.Array.IndexOf(list, t) >= 0;

    private Transform Resolve(Renderer r, out SimultanagnosiaTarget tag, out bool character)
    {
        tag = null;
        character = false;
        var item = r.transform;
        for (var t = item; t; t = t.parent)
        {
            if (t == playerRoot || t.TryGetComponent<Canvas>(out _)) return null;
            if (t.TryGetComponent(out SimultanagnosiaTarget marker) && marker.isActiveAndEnabled)
            {
                tag = marker;
                return marker.role == SimultanagnosiaTarget.Role.Environment ? null : t;
            }
            if (Listed(t, characters)) { character = true; return t; }
            if (Listed(t, groupedObjects)) return t;
            // ProBuilder 牆面之下也掛了獨立畫作；建築排除清單只作用於該層的模型。
            if (t == item && Listed(t, environment)) return null;
        }
        // 課桌組第三層分別是椅子、課桌及每一件文具，保留筆記本封面、內頁等子模型。
        for (var t = item; t; t = t.parent)
        {
            if (t.parent && t.parent.parent && t.parent.parent.TryGetComponent<ClassroomDeskRandomizer>(out _))
                return t;
            if (t.name.StartsWith("office_chair", System.StringComparison.Ordinal) ||
                t.name == "clock" || t.name == "fan_small" || t.name == "shelf" || t.name == "phone")
                return t;
        }
        // 排除整座房間、天花板與外殼；展品本身可能超過十公尺。
        Vector3 size = r.bounds.size;
        return Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 20 ? null : item;
    }

    private void Rebuild()
    {
        // 桌椅重建、其他物件啟停時，保留仍存在的注意目標。
        Transform previousRoot = CurrentTarget;
        float previousWeight = weight;
        Release();
        dirty = false;
        lastScan = Time.time;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (!r || r.forceRenderingOff || r.GetComponentInParent<Canvas>(true) ||
                (playerRoot && r.transform.IsChildOf(playerRoot))) continue;
            var root = Resolve(r, out var marker, out bool character);
            r.GetSharedMaterials(materials);
            bool late = r is SpriteRenderer;
            foreach (var m in materials)
                if (m && m.renderQueue > (int)RenderQueue.GeometryLast) late = true;

            Group group = null;
            if (root && (r is MeshRenderer || r is SkinnedMeshRenderer || r is SpriteRenderer))
            {
                if (!groups.TryGetValue(root, out group))
                {
                    group = new Group { root = root, previous = root.position, character = character,
                        animated = Listed(root, movingDisplays), tag = marker };
                    objects.Add(group);
                    groups.Add(root, group);
                }
                Mesh mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh :
                    r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                group.parts.Add(new Part { renderer = r, submeshes = !late && mesh ? mesh.subMeshCount : 0 });
            }
            // 透明畫作在合成之後繪製，分開管理，保留原有的 Canvas 與字型。
            if (late)
            {
                var sprite = r as SpriteRenderer;
                lateDraws.Add(new Transparent { renderer = r, group = group, sprite = sprite,
                    color = sprite ? sprite.color : Color.white });
                r.forceRenderingOff = true;
            }
        }
        materials.Clear();
        if (previousRoot && groups.TryGetValue(previousRoot, out var retained) &&
            previousRoot.gameObject.activeInHierarchy)
        {
            Focus = requested = retained;
            weight = previousWeight;
        }
    }

    private void LateUpdate()
    {
        if (!view) return;
        if (dirty) Rebuild();
        float dt = Time.deltaTime;
        if (dt <= 0 || DialogueManager.IsDialogueOpen) return;
        float now = Time.time;
        if (now >= nextScan)
        {
            Scan(now);
            nextScan = now + 1f / Mathf.Max(1, detectionHz);
            lastScan = now;
        }
        if (candidate != null && !candidate.root) candidate = null;
        // 快速掃過多個候選物時，舊目標也應在保留時間後消失。
        if (candidate != null) candidateTime += dt;
        if (candidate != null && (candidate == Focus || candidateTime >= focusDelay))
        {
            requested = candidate;
            awayTime = 0;
        }
        else
        {
            awayTime += dt;
            if (awayTime >= focusRetention) requested = null;
        }

        // 先淡出舊物件，避免兩個物件同時完整顯示。
        if (requested != Focus || (Focus != null && !Focus.root))
        {
            weight = Mathf.MoveTowards(weight, 0, dt / Mathf.Max(.01f, fadeOut));
            if (weight <= 0) Focus = requested;
        }
        if (Focus != null && Focus == requested)
            weight = Mathf.MoveTowards(weight, 1, dt / Mathf.Max(.01f, fadeIn));
        float alpha = FocusWeight;
        foreach (var item in lateDraws)
        {
            if (!item.renderer) continue;
            bool visible = item.group != null && item.group == Focus && alpha > (item.sprite ? 0 : .5f);
            if (item.renderer.forceRenderingOff == visible) item.renderer.forceRenderingOff = !visible;
            if (!visible || !item.sprite) continue;
            var c = item.color;
            c.a *= alpha;
            item.sprite.color = c;
        }
    }

    private void Scan(float now)
    {
        Camera other = Right;
        Vector3 origin = view.transform.position;
        if (other && other.isActiveAndEnabled) origin = (origin + other.transform.position) * .5f;
        Ray ray = new(origin, view.transform.forward);
        float max = focusDistance;
        int count = Physics.RaycastNonAlloc(ray, hits, max, view.cullingMask, QueryTriggerInteraction.Ignore);
        Transform blocker = null;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.distance >= max || (playerRoot && hit.transform.IsChildOf(playerRoot))) continue;
            max = hit.distance;
            blocker = hit.transform;
        }

        Group best = null;
        float bestScore = float.MaxValue;
        float cone = Mathf.Tan(focusRadius * Mathf.Deg2Rad);
        float seconds = Mathf.Max(.001f, now - lastScan);
        foreach (var group in objects)
        {
            var root = group.root;
            if (!root || !root.gameObject.activeInHierarchy) continue;
            Vector3 pos = root.position;
            float speed = (pos - group.previous).magnitude / seconds;
            group.previous = pos;
            group.movement = Mathf.MoveTowards(group.movement, Mathf.Clamp01(speed), seconds * 5);
            float motion = group.animated || (group.tag && group.tag.animated) ? 1 : group.movement;
            float pull = motion * motionAttraction;
            float priority = group.tag ? group.tag.priority : 1;
            bool atSurface = blocker && (blocker.IsChildOf(root) || root.IsChildOf(blocker));
            foreach (var part in group.parts)
            {
                Renderer r = part.renderer;
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy ||
                    (view.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                Bounds bounds = r.bounds;
                Vector3 delta = bounds.center - origin;
                float z = Vector3.Dot(delta, ray.direction);
                if (z <= .01f || z > focusDistance + 4) continue;
                float radius = cone * z * (1 + pull);
                if (bounds.SqrDistance(ray.GetPoint(z)) > radius * radius + bounds.extents.sqrMagnitude) continue;

                // 轉到模型的方向座標判定，避免斜放畫作的世界包圍盒擋住附近小物。
                Transform tr = r.transform;
                var inverse = group.character ? Quaternion.identity : Quaternion.Inverse(tr.rotation);
                var local = new Ray(inverse * -delta, inverse * ray.direction);
                Vector3 size = group.character ? bounds.size : Vector3.Scale(r.localBounds.size, tr.lossyScale);
                size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                var box = new Bounds(Vector3.zero, size);
                bool direct = box.IntersectRay(local, out float distance);
                if (!direct)
                {
                    box.Expand(2 * radius);
                    if (!box.IntersectRay(local, out distance)) continue;
                    distance += radius;
                }
                if (distance > focusDistance || (!atSurface && distance > max + .055f)) continue;
                float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                bool detail = group.tag ? group.tag.role == SimultanagnosiaTarget.Role.Detail :
                    !group.character && extent <= detailSize;
                // 偏好直接命中。小物在桌面附近競爭，避免遠方物件跨越前景。
                float score = distance + (direct ? 0 : .25f + radius) -
                    (detail ? localCapture * .38f : 0) - pull * .3f -
                    (group == Focus ? .04f : 0) - (priority - 1) * .3f;
                if (score >= bestScore) continue;
                best = group;
                bestScore = score;
            }
        }
        if (best != candidate)
        {
            candidate = best;
            candidateTime = 0;
        }
    }
}
