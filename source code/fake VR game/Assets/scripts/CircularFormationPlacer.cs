using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class CircularFormationPlacer : MonoBehaviour
{
    public enum SourceMode
    {
        InstantiatePrefabs, // 依照指定數量自動生成 Prefab
        ArrangeChildren     // 直接排列已放在此物件底下的現有子物件
    }

    public enum FacingMode
    {
        FaceInward,    // 全部朝向圓心（適合大廳畫作、座位、圍圈 NPC）
        FaceOutward,   // 全部背對圓心朝外（適合展柱、圓形展示台）
        FollowTangent, // 沿著圓周切線方向排隊（適合巡邏或隊列）
        KeepIdentity   // 維持與父物件相同的預設朝向
    }

    [Header("1. 來源與數量設定")]
    public SourceMode sourceMode = SourceMode.InstantiatePrefabs;
    [Tooltip("要排列的 Prefab 清單（放入 1 個會重複生成；放入多個會依序循環排列）")]
    public List<GameObject> prefabs = new List<GameObject>();
    [Tooltip("要生成的物體總數量（在 InstantiatePrefabs 模式下有效）")]
    [Min(1)]
    public int count = 8;

    [Header("2. 物件大小與縮放控制")]
    [Tooltip("整體等比例縮放倍率（1 = 原始大小，0.5 = 縮小一半，2 = 放大兩倍）")]
    [Min(0.01f)]
    public float uniformScale = 1f;
    [Tooltip("X / Y / Z 三軸獨立縮放倍率（可單獨拉高或壓扁物件）")]
    public Vector3 axisScaleMultiplier = Vector3.one;
    [Tooltip("每個物件依序遞增/遞減的大小差（0 = 全部一樣大；大於 0 可做出由小到大的隊列）")]
    public float progressiveScaleStep = 0f;
    [Tooltip("隨機大小微調幅度（0 = 完全一致；0.15 = 在 ±15% 範圍內自然變化）")]
    [Range(0f, 0.8f)]
    public float randomScaleVariance = 0f;

    [Header("3. 形狀與弧度控制")]
    [Tooltip("X 軸半徑（Radius X 與 Radius Z 相等時為正圓，不同時為橢圓）")]
    [Min(0.1f)]
    public float radiusX = 5f;
    [Tooltip("Z 軸半徑（Radius X 與 Radius Z 相等時為正圓，不同時為橢圓）")]
    [Min(0.1f)]
    public float radiusZ = 5f;

    [Tooltip("隊列展開的總角度：360 = 完整封閉圓形；180 = 半圓形；270 = 留出缺口的弧形")]
    [Range(10f, 360f)]
    public float arcAngle = 360f;
    [Tooltip("第一個物體的起始角度（度）")]
    [Range(-180f, 180f)]
    public float startAngle = 0f;

    [Header("4. 高度、朝向與隨機旋轉設定")]
    [Tooltip("相對於中心點的高度偏移")]
    public float heightOffset = 0f;
    [Tooltip("每個物體依序遞增的高度差（設為 0 為平面圓；大於 0 可做出螺旋階梯隊列）")]
    public float spiralHeightStep = 0f;

    public FacingMode facingMode = FacingMode.FaceInward;
    [Tooltip("固定角度微調（若 3D 模型正面不是 Z 軸，可在此修正 Y 軸角度）")]
    public Vector3 additionalRotationOffset = Vector3.zero;
    [Tooltip("X / Y / Z 三軸隨機旋轉範圍（度）：例如 Y 設為 180 代表在 ±180° 內隨機水平轉向；全設為 180 代表完全隨機 3D 翻轉")]
    public Vector3 randomRotationRange = Vector3.zero;
    [Tooltip("隨機種子碼（同時控制隨機大小與隨機旋轉，固定數值可避免調整半徑或數量時角度亂跳）")]
    public int randomSeed = 42;

    [Header("5. 編輯器即時預覽")]
    [Tooltip("勾選後，在 Inspector 調整數量、大小、旋轉或半徑都會即時在場景中重新排列")]
    public bool autoUpdateInEditor = true;

    private bool isQueuedUpdate = false;

    void Start()
    {
        if (sourceMode == SourceMode.InstantiatePrefabs && transform.childCount == 0)
        {
            RebuildFormation();
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (!autoUpdateInEditor || Application.isPlaying) return;

        if (!isQueuedUpdate)
        {
            isQueuedUpdate = true;
            EditorApplication.delayCall += () =>
            {
                isQueuedUpdate = false;
                if (this != null && autoUpdateInEditor && !Application.isPlaying)
                {
                    RebuildFormation();
                }
            };
        }
    }
#endif

    [ContextMenu("立即排列 / 生成圓形隊列")]
    public void RebuildFormation()
    {
        if (sourceMode == SourceMode.InstantiatePrefabs)
        {
            ClearChildren();

            List<GameObject> validPrefabs = new List<GameObject>();
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (prefabs[i] != null) validPrefabs.Add(prefabs[i]);
            }

            if (validPrefabs.Count == 0) return;

            for (int i = 0; i < count; i++)
            {
                GameObject chosenPrefab = validPrefabs[i % validPrefabs.Count];
                GameObject instance = InstantiateItem(chosenPrefab);
                instance.name = $"{chosenPrefab.name}_{i + 1:00}";
                ApplyTransformAtIndex(instance.transform, i, count);
            }
        }
        else
        {
            int childCount = transform.childCount;
            for (int i = 0; i < childCount; i++)
            {
                ApplyTransformAtIndex(transform.GetChild(i), i, childCount);
            }
        }
    }

    [ContextMenu("隨機更換種子碼（重新洗牌旋轉與大小）")]
    public void RandomizeSeedAndRebuild()
    {
        randomSeed = Random.Range(1, 99999);
        RebuildFormation();
    }

    [ContextMenu("清除已生成的子物件")]
    public void ClearChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (Application.isPlaying)
                Destroy(child);
            else
                DestroyImmediate(child);
        }
    }

    private GameObject InstantiateItem(GameObject prefab)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, transform);
        }
#endif
        return Instantiate(prefab, transform);
    }

    private void ApplyTransformAtIndex(Transform target, int index, int totalCount)
    {
        if (totalCount <= 0) return;

        // 1. 計算圓周座標
        float angleStep = 0f;
        if (totalCount > 1)
        {
            angleStep = Mathf.Approximately(arcAngle, 360f)
                ? 360f / totalCount
                : arcAngle / (totalCount - 1);
        }

        float currentAngleDeg = startAngle + angleStep * index;
        float rad = currentAngleDeg * Mathf.Deg2Rad;

        float x = Mathf.Sin(rad) * radiusX;
        float z = Mathf.Cos(rad) * radiusZ;
        float y = heightOffset + spiralHeightStep * index;

        target.localPosition = new Vector3(x, y, z);

        // 2. 產生該物件專屬的確定性隨機數值（確保調整其他參數時角度與大小保持穩定）
        bool hasRandomScale = randomScaleVariance > 0.0001f;
        bool hasRandomRot = randomRotationRange.sqrMagnitude > 0.0001f;

        float scaleVarianceSample = 0f;
        Vector3 randomEulerOffset = Vector3.zero;

        if (hasRandomScale || hasRandomRot)
        {
            Random.State prevState = Random.state;
            Random.InitState(randomSeed + index * 97);

            if (hasRandomScale)
            {
                scaleVarianceSample = Random.Range(-randomScaleVariance, randomScaleVariance);
            }

            if (hasRandomRot)
            {
                randomEulerOffset = new Vector3(
                    Mathf.Abs(randomRotationRange.x) > 0.001f ? Random.Range(-randomRotationRange.x, randomRotationRange.x) : 0f,
                    Mathf.Abs(randomRotationRange.y) > 0.001f ? Random.Range(-randomRotationRange.y, randomRotationRange.y) : 0f,
                    Mathf.Abs(randomRotationRange.z) > 0.001f ? Random.Range(-randomRotationRange.z, randomRotationRange.z) : 0f
                );
            }

            Random.state = prevState;
        }

        // 3. 計算朝向與隨機旋轉
        Vector3 radialOut = new Vector3(x, 0f, z);
        if (radialOut.sqrMagnitude < 0.0001f) radialOut = Vector3.forward;
        radialOut.Normalize();

        Quaternion baseRot = Quaternion.identity;
        switch (facingMode)
        {
            case FacingMode.FaceInward:
                baseRot = Quaternion.LookRotation(-radialOut, Vector3.up);
                break;
            case FacingMode.FaceOutward:
                baseRot = Quaternion.LookRotation(radialOut, Vector3.up);
                break;
            case FacingMode.FollowTangent:
                Vector3 tangent = Vector3.Cross(Vector3.up, radialOut).normalized;
                baseRot = Quaternion.LookRotation(tangent, Vector3.up);
                break;
            case FacingMode.KeepIdentity:
                baseRot = Quaternion.identity;
                break;
        }

        target.localRotation = baseRot
            * Quaternion.Euler(additionalRotationOffset)
            * Quaternion.Euler(randomEulerOffset);

        // 4. 計算大小縮放
        float scaleFactor = uniformScale + progressiveScaleStep * index;
        if (hasRandomScale)
        {
            scaleFactor *= (1f + scaleVarianceSample);
        }

        scaleFactor = Mathf.Max(0.01f, scaleFactor);
        target.localScale = new Vector3(
            axisScaleMultiplier.x * scaleFactor,
            axisScaleMultiplier.y * scaleFactor,
            axisScaleMultiplier.z * scaleFactor
        );
    }

    void OnDrawGizmosSelected()
    {
        Matrix4x4 oldMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(transform.position + transform.up * heightOffset, transform.rotation, Vector3.one);

        Gizmos.color = new Color(0.2f, 0.9f, 0.85f, 0.85f);
        int segments = 48;
        float step = arcAngle / segments;

        Vector3 prevPoint = Vector3.zero;
        for (int i = 0; i <= segments; i++)
        {
            float rad = (startAngle + step * i) * Mathf.Deg2Rad;
            Vector3 point = new Vector3(Mathf.Sin(rad) * radiusX, 0f, Mathf.Cos(rad) * radiusZ);
            if (i > 0)
            {
                Gizmos.DrawLine(prevPoint, point);
            }
            prevPoint = point;
        }

        Gizmos.matrix = oldMatrix;
    }
}