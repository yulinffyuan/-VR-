using UnityEngine;
using UnityEngine.UI;

/// <summary>選單使用 0～100 刻度，PlayerPrefs 與相機一律使用實際倍率。</summary>
public static class LookSensitivity
{
    // 早期版本將滑桿數字直接當成倍率。沿用原鍵名和單位，載入時反推滑桿位置。
    private const string TouchKey = "JoystickSensitivity";
    private const string GyroKey = "GyroSensitivity";
    private const float TouchMax = 3f;
    private const float GyroMax = 1.5f;

    public static float TouchMultiplier => ReadMultiplier(TouchKey, TouchMax);
    public static float GyroMultiplier => ReadMultiplier(GyroKey, GyroMax);

    private static float ReadMultiplier(string key, float maximum)
    {
        float value = PlayerPrefs.GetFloat(key, 1f);
        return float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Clamp(value, 0f, maximum);
    }

    private static float ToMultiplier(float slider, float maximum)
    {
        // 選單只顯示整數。顯示 0、50 或 100 時，確保恰好關閉、1 倍或滿刻度。
        int label = Mathf.RoundToInt(slider);
        if (label == 0) return 0f;
        if (label == 50) return 1f;
        if (label == 100) return maximum;
        return slider <= 50f
            ? Mathf.Lerp(0f, 1f, slider / 50f)
            : Mathf.Lerp(1f, maximum, (slider - 50f) / 50f);
    }

    private static float ToSlider(float multiplier, float maximum)
    {
        return multiplier <= 1f
            ? 50f * multiplier
            : 50f + 50f * (multiplier - 1f) / (maximum - 1f);
    }

    public static void LoadSliders(Slider touch, Slider gyro)
    {
        if (touch != null) touch.value = ToSlider(TouchMultiplier, TouchMax);
        if (gyro != null) gyro.value = ToSlider(GyroMultiplier, GyroMax);
    }

    public static void SaveSliders(Slider touch, Slider gyro)
    {
        if (touch != null) PlayerPrefs.SetFloat(TouchKey, ToMultiplier(touch.value, TouchMax));
        if (gyro != null) PlayerPrefs.SetFloat(GyroKey, ToMultiplier(gyro.value, GyroMax));
    }
}
