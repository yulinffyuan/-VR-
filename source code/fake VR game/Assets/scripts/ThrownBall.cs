using System;
using UnityEngine;

public enum BallSpeedProfile
{
    Constant,            // 0. 等速球：穩定拋物線
    ChangeUpDecelerate,  // 1. 減速變速球（煞車球）：出手極快、靠近玩家時突然變慢懸浮（最易誘發太早出手）
    LateSurgeAccelerate, // 2. 加速尾勁球：前半段慢速飄浮、後半段突然加速衝向眼前（考驗反應）
    MidAirHesitation,    // 3. 空中頓挫球：快 ➔ 飛行中段突然減速停頓 ➔ 再次加速逼近
    CustomCurve          // 4. 自訂曲線：完全依照 Inspector 的 AnimationCurve 變化
}

public class ThrownBall : MonoBehaviour
{
    private Vector3 startPos;
    private Vector3 targetPos;
    private float flightDuration;
    private float arcHeight;
    private Transform playerCamera;

    private BallSpeedProfile speedProfile = BallSpeedProfile.Constant;
    private float variationIntensity = 0.7f;
    private AnimationCurve customProgressCurve;

    private float elapsed = 0f;
    private bool isFlying = false;
    private Action<ThrownBall> onMissedCallback;

    public float CurrentDistanceToPlayer =>
        playerCamera != null ? Vector3.Distance(transform.position, playerCamera.position) : 999f;

    public bool IsFlying => isFlying;
    public BallSpeedProfile ActiveProfile => speedProfile;

    public void Launch(
        Vector3 origin,
        Vector3 destination,
        float duration,
        float height,
        Transform camTransform,
        BallSpeedProfile profile,
        float intensity,
        AnimationCurve curve,
        Action<ThrownBall> onMissed)
    {
        startPos = origin;
        targetPos = destination;
        flightDuration = Mathf.Max(0.35f, duration);
        arcHeight = height;
        playerCamera = camTransform;

        speedProfile = profile;
        variationIntensity = Mathf.Clamp01(intensity);
        customProgressCurve = curve;
        onMissedCallback = onMissed;

        elapsed = 0f;
        isFlying = true;
        transform.position = startPos;
        if (RiddochModeController.Active) RiddochModeController.Active.TrackBall(transform);
    }

    void Update()
    {
        if (!isFlying) return;

        elapsed += Time.deltaTime;
        float rawT = elapsed / flightDuration;

        // 將線性時間 rawT 映射為變速後的空間進度 progress（確保 rawT = 1.0 時精準抵達玩家胸前）
        float progress = EvaluateFlightProgress(rawT);

        Vector3 horizontalPos = Vector3.LerpUnclamped(startPos, targetPos, progress);
        float verticalArc = 4f * arcHeight * progress * (1f - progress);
        transform.position = horizontalPos + Vector3.up * verticalArc;

        // 依即時速度比例調整球體自轉快慢，讓紋理旋轉也符合真實動能
        float instantSpeedRatio = GetInstantaneousSpeedRatio(rawT);
        transform.Rotate(new Vector3(220f, 110f, 60f) * instantSpeedRatio * Time.deltaTime, Space.Self);

        // 當球已飛過目標點（progress > 1.25）且超過目標時間 0.35 秒後判定漏接消失
        float pastTargetTime = elapsed - flightDuration;
        if (progress > 1.25f && pastTargetTime > 0.35f)
        {
            isFlying = false;
            onMissedCallback?.Invoke(this);
        }
    }

    private float EvaluateFlightProgress(float rawT)
    {
        if (rawT <= 0f) return 0f;

        if (rawT <= 1f)
        {
            return EvaluateNormalizedCurve(rawT);
        }

        // rawT > 1.0（球已飛過玩家身邊）：維持抵達瞬間的末速度切線繼續往身後飛去，避免速度突變
        float p1 = EvaluateNormalizedCurve(1f);
        float pPrev = EvaluateNormalizedCurve(0.98f);
        float exitSlope = Mathf.Max(0.25f, (p1 - pPrev) / 0.02f);
        return p1 + exitSlope * (rawT - 1f);
    }

    private float EvaluateNormalizedCurve(float t)
    {
        // 限制最大強度為 0.85，確保球在任何階段都保持向前推進、不會在空中倒退
        float k = variationIntensity * 0.85f;

        switch (speedProfile)
        {
            case BallSpeedProfile.ChangeUpDecelerate:
            {
                // 前快後慢：1 - (1 - t)^2.3
                float decel = 1f - Mathf.Pow(1f - t, 2.3f);
                return Mathf.Lerp(t, decel, k);
            }
            case BallSpeedProfile.LateSurgeAccelerate:
            {
                // 前慢後快：t^2.3
                float accel = Mathf.Pow(t, 2.3f);
                return Mathf.Lerp(t, accel, k);
            }
            case BallSpeedProfile.MidAirHesitation:
            {
                // 快 -> 空中中段頓挫變慢 -> 再次加速
                float wave = Mathf.Sin(t * Mathf.PI * 2f) * (0.145f * (variationIntensity));
                return t + wave;
            }
            case BallSpeedProfile.CustomCurve:
            {
                if (customProgressCurve != null && customProgressCurve.length >= 2)
                    return customProgressCurve.Evaluate(t);
                return t;
            }
            case BallSpeedProfile.Constant:
            default:
                return t;
        }
    }

    private float GetInstantaneousSpeedRatio(float rawT)
    {
        float t0 = Mathf.Clamp01(rawT - 0.01f);
        float t1 = Mathf.Clamp01(rawT + 0.01f);
        if (Mathf.Approximately(t1, t0)) return 1f;
        return Mathf.Clamp((EvaluateNormalizedCurve(t1) - EvaluateNormalizedCurve(t0)) / (t1 - t0), 0.2f, 3.0f);
    }

    public void MarkAsCaught()
    {
        isFlying = false;
    }
}