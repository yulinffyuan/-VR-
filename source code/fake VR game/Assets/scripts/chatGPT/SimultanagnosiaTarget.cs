using UnityEngine;

// 選填。未標記的家具預設逐件選取，角色則由控制器合併整套骨架。
[DisallowMultipleComponent]
public sealed class SimultanagnosiaTarget : MonoBehaviour
{
    public enum Role { Object, Detail, Environment }
    [Tooltip("Object 合併子模型，Detail 優先捕捉小物，Environment 只保留空間提示。巢狀物件以最近的標記為準。")]
    public Role role;
    [Range(.25f, 3)] public float priority = 1;
    [Tooltip("例如移動展品，即使模型位置固定也可吸引注意。")]
    public bool animated;

    private void OnEnable() => SimultanagnosiaController.RequestRefresh();
    private void OnDisable() => SimultanagnosiaController.RequestRefresh();
}
