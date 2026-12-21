using System;
using System.Collections.Generic;
using UnityEngine;

// 模式 7 專用。任務與視覺分離，測試時切換效果不會重設接球進度。
[DisallowMultipleComponent, DefaultExecutionOrder(1200)]
public sealed class AkinetopsiaMode : MonoBehaviour
{
    public const int Mode = 7;

    [Serializable]
    public sealed class Actor
    {
        public Transform target;
        [Range(0, 30)] public float movementHz = 5;
        [Range(0, 30)] public float animationHz = 5;
        [NonSerialized] internal AkinetopsiaPose pose;
    }

    [Header("運動盲｜拋球練習")]
    public BallCatchingChallenge challenge;
    public GazeInteractor gaze;
    [Header("對話與配音｜僅用於模式 7")]
    public List<DialogueLine> invitation = new();
    public List<DialogueLine> conclusion = new();
    public List<DialogueLine> afterPractice = new();

    [Header("顯示更新頻率（Hz）｜0 表示連續更新")]
    [Tooltip("只影響球的外觀。實際飛行、變速和接球窗口照常運作。")]
    [Range(0, 30)] public float ballHz = 4;
    [Tooltip("每個角色可分開指定位置與朝向、骨架動作的更新頻率。")]
    public Actor[] actors = Array.Empty<Actor>();

    [Header("動態展示｜只抽取畫面，維持原有時間軸")]
    public KineticStripeDisplay stripes;
    [Range(0, 30)] public float stripeHz = 5;
    public Renderer flowPanel;
    [Range(0, 30)] public float flowHz = 5;

    private VisualEffectManager effects;
    private InteractableObject partner;
    private NPCBehaviorController speaker;
    private TaskManager tasks;
    private bool entered, ready, sampling;
    private string progressLabel;
    private MaterialPropertyBlock panelProperties;
    private static readonly int PanelRate = Shader.PropertyToID("_MotionSampleHz");
    private float appliedRate = -1;
    private Transform ballImage;
    private float nextBall;
    private Vector3 heldPosition;
    private Quaternion heldRotation;

    private void Awake()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) != Mode) enabled = false;
    }

    private void Start()
    {
        if (PlayerPrefs.GetInt("SelectedDefect", 0) != Mode) return;
        effects = GetComponent<VisualEffectManager>();
        tasks = TaskManager.Instance;
        if (!effects || !challenge || !tasks || !gaze ||
            !challenge.TryGetComponent(out partner))
        {
            Debug.LogError("運動盲缺少管理器、接球同學或互動元件。", this);
            enabled = false;
            return;
        }
        speaker = challenge.GetComponent<NPCBehaviorController>();
        ready = true;
        Bind();
    }

    private void OnEnable()
    {
        if (ready) Bind();
    }

    private void Bind()
    {
        partner.RuntimeInteraction = Talk;
        challenge.motionPractice = this;
        gaze.catchFocus = challenge;
    }

    private void Talk(InteractableObject target)
    {
        if (!DialogueManager.CanStartNewDialogue || !DialogueManager.Instance ||
            challenge.IsRunning || !tasks) return;
        if (tasks.IsTaskCompleted)
        {
            DialogueManager.Instance.StartDialogue(afterPractice, speakerNpc: speaker);
            return;
        }
        if (tasks.CurrentStepIndex == 1)
        {
            BeginPractice();
            return;
        }
        if (entered || tasks.CurrentStepIndex != 0) return;
        entered = true;
        DialogueManager.Instance.StartDialogue(invitation, onComplete: BeginPractice, speakerNpc: speaker);
    }

    private void BeginPractice()
    {
        if (!this || !isActiveAndEnabled || !tasks || !challenge || challenge.IsRunning) return;
        tasks.CompletePracticeStep(0);
        if (tasks.CurrentStepIndex != 1) return;
        progressLabel ??= tasks.GetCurrentStepData().stepDescription;
        challenge.StartChallenge();
        ShowScore(0);
    }

    internal void ShowScore(int caught)
    {
        if (!tasks || tasks.CurrentStepIndex != 1 || progressLabel == null) return;
        var step = tasks.GetCurrentStepData();
        if (step == null) return;
        step.stepDescription = $"{progressLabel}（{caught} / {challenge.requiredCatches}）";
        tasks.RefreshTaskUI();
    }

    internal void Finish(Action notify)
    {
        void Done()
        {
            if (!this || !tasks || tasks.CurrentStepIndex != 1) return;
            tasks.CompletePracticeStep(1);
            notify?.Invoke();
        }
        if (DialogueManager.Instance)
            DialogueManager.Instance.StartDialogue(conclusion, onComplete: Done, speakerNpc: speaker);
        else Done();
    }

    // 拋球物件本身持續飛行。只把外觀放在子節點，碰撞器及 ThrownBall 留在原處。
    internal void TrackBall(GameObject ball)
    {
        ballImage = null;
        if (!ball.TryGetComponent<MeshFilter>(out var mesh) ||
            !ball.TryGetComponent<MeshRenderer>(out var source)) return;
        var image = new GameObject("運動盲｜球體外觀", typeof(MeshFilter), typeof(MeshRenderer));
        image.layer = ball.layer;
        ballImage = image.transform;
        ballImage.SetParent(ball.transform, false);
        image.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
        var visual = image.GetComponent<MeshRenderer>();
        visual.sharedMaterials = source.sharedMaterials;
        visual.shadowCastingMode = source.shadowCastingMode;
        visual.receiveShadows = source.receiveShadows;
        source.enabled = false;
        nextBall = 0;
    }

    private void LateUpdate()
    {
        if (!ready) return;
        bool active = effects && effects.isActiveAndEnabled && effects.MotionSampling;
        if (sampling != active) SetSampling(active);
        if (!active) return;
        if (stripes) stripes.motionSampleHz = stripeHz;
        ApplyPanelRate(flowHz);
        float now = Time.time;
        foreach (var actor in actors)
            if (actor != null && actor.target && actor.target.gameObject.activeInHierarchy)
                actor.pose?.Sample(now, actor.movementHz, actor.animationHz);
        if (ballImage)
        {
            if (Due(now, ballHz, ref nextBall))
                ballImage.parent.GetPositionAndRotation(out heldPosition, out heldRotation);
            ballImage.SetPositionAndRotation(heldPosition, heldRotation);
        }
    }

    internal static bool Due(float now, float hz, ref float next)
    {
        if (hz <= 0) { next = 0; return true; }
        float period = 1f / hz;
        if (next > now && next - now <= period) return false;
        // 保留小數時間餘量，掉幀後只取當前姿勢。
        next = next <= 0 || Mathf.Abs(next - now) >= period ? now + period : next + period;
        return true;
    }

    private void SetSampling(bool active)
    {
        sampling = active;
        foreach (var actor in actors)
        {
            if (actor == null) continue;
            actor.pose?.Dispose();
            actor.pose = active && actor.target ? new AkinetopsiaPose(actor.target) : null;
        }
        if (ballImage) ballImage.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        nextBall = 0;
        if (active) return;
        if (stripes) stripes.motionSampleHz = 0;
        ApplyPanelRate(0);
    }

    private void ApplyPanelRate(float hz)
    {
        if (!flowPanel || appliedRate == hz) return;
        panelProperties ??= new MaterialPropertyBlock();
        flowPanel.GetPropertyBlock(panelProperties);
        panelProperties.SetFloat(PanelRate, hz);
        flowPanel.SetPropertyBlock(panelProperties);
        appliedRate = hz;
    }

    private void OnDisable()
    {
        if (!ready) return;
        if (sampling) SetSampling(false);
        if (partner && partner.RuntimeInteraction == Talk) partner.RuntimeInteraction = null;
        if (gaze && gaze.catchFocus == challenge) gaze.catchFocus = null;
        if (challenge && challenge.motionPractice == this) challenge.motionPractice = null;
    }
}
