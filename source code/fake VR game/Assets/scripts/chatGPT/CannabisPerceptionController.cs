using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>由 VisualEffectManager 啟閉。形變獨立於感官事件，不影響玩家輸入和全域時間。</summary>
[DisallowMultipleComponent]
public sealed class CannabisPerceptionController : MonoBehaviour
{
    [Header("場景綁定")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private BallCatchingChallenge challenge;
    [SerializeField] private Shader perceptionShader;

    [Header("失焦與慢動作輪替（秒）")]
    [SerializeField, Min(0)] private float firstEventDelay = 2f;
    [SerializeField] private Vector2 cooldown = new Vector2(2f, 4f);
    [SerializeField, Min(.05f)] private float fadeIn = .8f;
    [SerializeField, Min(.05f)] private float fadeOut = .6f;

    [Header("大麻模式專屬混音")]
    [SerializeField] private CannabisAudioSettings sound = new CannabisAudioSettings();

    [Header("腳步突出（依實際走動時間獨立觸發）")]
    [SerializeField] private bool emphasizeSteps = true;
    [SerializeField, Range(1f,3f)] private float footstepGain = 2.4f;
    [SerializeField, Range(0,1)] private float ambienceDuringSteps = .35f;
    [SerializeField, Min(.1f)] private float stepSeconds = 5f;
    [SerializeField] private Vector2 stepCooldown = new Vector2(4,7);
    [SerializeField, Min(0)] private float firstStepDelay = .25f;

    [Header("隨機失焦（半徑以 1080p 為準）")]
    [SerializeField] private bool enableDefocus = true;
    [SerializeField, Range(0,16)] private float blurPixels = 7f;
    [SerializeField] private Vector2 blurSeconds = new Vector2(1f, 3f);

    [Header("注視同一物件時周邊失焦")]
    [SerializeField] private bool enableFixation = true;
    [SerializeField, Min(.1f)] private float fixationSeconds = 1.4f;
    [SerializeField, Min(1)] private float gazeDistance = 16f;
    [SerializeField] private LayerMask gazeLayers = Physics.DefaultRaycastLayers;
    [SerializeField, Range(0,14)] private float peripheralPixels = 7f;
    [SerializeField, Range(.08f,.6f)] private float clearRadius = .2f;

    [Header("持續形變與對比（獨立於其他事件）")]
    [SerializeField] private bool enableWarp = true;
    [Tooltip("形變最大位移，相對於畫面高度。")]
    [SerializeField, Range(0,.05f)] private float warpAmount = .024f;
    [SerializeField, Range(.1f,3)] private float warpSpeed = 1.2f;
    [Tooltip("每輪強形變的秒數，進入場景就開始。")]
    [SerializeField, Min(.1f)] private float warpSeconds = 4f;
    [Tooltip("強形變之間的緩和秒數。設成 0 可維持強形變。")]
    [SerializeField, Min(0)] private float warpRestSeconds = 2.5f;
    [Tooltip("緩和期間保留的形變比例。")]
    [SerializeField, Range(0,1)] private float warpBaseline = .35f;
    [SerializeField, Range(0,.3f)] private float contrastLoss = .09f;
    [SerializeField, Range(0,1)] private float vrVisualStrength = .55f;

    [Header("互動期間的形變（相對於 Warp Amount）")]
    [Tooltip("對話期間持續流動的形變強度。0 為關閉，1 為平時的峰值。")]
    [SerializeField, Range(0,1)] private float dialogueWarpStrength = .45f;
    [Tooltip("從開始拋球到接球結束的形變強度。接球期間優先使用這個值。")]
    [SerializeField, Range(0,1)] private float ballWarpStrength = .30f;

    [Header("局部慢動作（自動尋找場景 NPC）")]
    [SerializeField] private bool enableSlowMotion = true;
    [Tooltip("遲緩期間的水平移動倍率，步行和衝刺共用。1 代表不減速。")]
    [SerializeField, Range(.4f,1f)] private float playerSpeed = .7f;
    [SerializeField, Range(.35f,1)] private float npcSpeed = .65f;
    [SerializeField, Min(.1f)] private float slowSeconds = 5f;
    [SerializeField] private Animator[] extraScenery = System.Array.Empty<Animator>();

    [Header("接球期間（保留原本距離判定）")]
    [SerializeField, Range(0,1)] private float alternatePitchSlowdown = .75f;
    [SerializeField, Range(0,1)] private float ambienceDuringBall = .55f;
    [SerializeField, Range(0,1)] private float ballSoundLevel = 1f;

    private enum Effect { Blur, Slow, Count }
    private Effect effect;
    private float delay, elapsed, hold, strength, fixation, gazeTime, baseWeight;
    private float phase, warpTime, warpStrength, interactionBlend;
    private bool playing, moving, stepBurst;
    private float stepTimer, stepWeight;
    private Vector3 previousPosition, lookDirection;
    private Collider lookTarget;
    private Material material;
    private CannabisPerceptionPass pass;
    private readonly Dictionary<Animator,float> animations = new Dictionary<Animator,float>();
    private readonly Dictionary<NavMeshAgent,float> agents = new Dictionary<NavMeshAgent,float>();

    internal static CannabisPerceptionController Active { get; private set; }
    private bool Catching => challenge && challenge.IsRunning;
    private bool Blocked => Time.timeScale == 0 || PauseMenuManager.IsMenuOpen;
    private float Level(Effect which) => effect == which ? strength : 0f;
    internal CannabisAudioSettings Sound => sound;
    internal float StepGain => Mathf.Lerp(1, footstepGain, stepWeight);
    internal float PlayerRate => !enableSlowMotion || Catching || DialogueManager.IsDialogueOpen
        ? 1f : Mathf.Lerp(1, playerSpeed, Level(Effect.Slow));
    internal float Ambience => Blocked || DialogueManager.IsDialogueOpen ? 1 :
        Catching ? ambienceDuringBall : Mathf.Lerp(1, ambienceDuringSteps, stepWeight);
    internal float BallLevel => ballSoundLevel;
    internal float PitchSlowdown => alternatePitchSlowdown;
    internal float MotionRate => Mathf.Lerp(1, npcSpeed, Level(Effect.Slow));

    private void OnEnable()
    {
        Active = this;
        if (!playerCamera) playerCamera = Camera.main;
        if (!playerCamera) { enabled = false; return; }
        previousPosition = playerCamera.transform.position;
        playing = stepBurst = false;
        stepWeight = 0;
        stepTimer = firstStepDelay;
        effect = Effect.Blur;
        phase = warpTime = warpStrength = interactionBlend = 0;
        delay = firstEventDelay;
        foreach (var npc in FindObjectsByType<NPCBehaviorController>(FindObjectsInactive.Include))
        {
            if (npc.TryGetComponent(out Animator animator)) animations[animator] = animator.speed;
            // 自行避障的同學每幀重算速度，在她的腳本套用倍率，避免累乘。
            if (npc.TryGetComponent(out NavMeshAgent agent) && !npc.GetComponent<ChatGPTWanderAvoidance>())
                agents[agent] = agent.speed;
        }
        foreach (var npc in FindObjectsByType<ChatGPTWanderAvoidance>(FindObjectsInactive.Include))
            if (npc.TryGetComponent(out Animator animator)) animations[animator] = animator.speed;
        foreach (var anim in extraScenery)
            if (anim) animations[anim] = anim.speed;
        if (perceptionShader && perceptionShader.isSupported)
        {
            material = CoreUtils.CreateEngineMaterial(perceptionShader);
            pass = new CannabisPerceptionPass(material);
            RenderPipelineManager.beginCameraRendering += RenderEye;
        }
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= RenderEye;
        SetRate(1);
        agents.Clear();
        animations.Clear();
        strength = fixation = gazeTime = baseWeight = 0;
        lookTarget = null;
        if (Active == this) Active = null;
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    private void SetRate(float rate)
    {
        foreach (var item in animations) if (item.Key) item.Key.speed = item.Value * rate;
        foreach (var item in agents) if (item.Key) item.Key.speed = item.Value * rate;
    }

    private static float Sample(Vector2 range) =>
        Mathf.Max(.05f, Random.Range(Mathf.Min(range.x,range.y), Mathf.Max(range.x,range.y)));

    // 音效管理器在本幀水平位移與重力都完成後回報，原地轉頭不會冒出腳步。
    internal void UpdateStepFocus(bool walking, float dt)
    {
        if (!emphasizeSteps || Blocked || DialogueManager.IsDialogueOpen || Catching)
        {
            stepWeight = 0;
            stepTimer = firstStepDelay;
            stepBurst = false;
            return;
        }
        if (walking && (stepTimer -= dt) <= 0)
        {
            stepBurst = !stepBurst;
            stepTimer = stepBurst ? stepSeconds : Sample(stepCooldown);
        }
        bool emphasize = stepBurst && walking;
        stepWeight = Mathf.MoveTowards(stepWeight, emphasize ? 1 : 0,
            dt / Mathf.Max(.05f, emphasize ? fadeIn : fadeOut));
    }

    private void BeginNext()
    {
        for (int i = 0; i < (int)Effect.Count; i++)
        {
            effect = (Effect)(((int)effect + 1) % (int)Effect.Count);
            switch (effect)
            {
                case Effect.Blur when enableDefocus: hold = Sample(blurSeconds); break;
                case Effect.Slow when enableSlowMotion: hold = slowSeconds; break;
                default: continue;
            }
            elapsed = 0;
            playing = true;
            return;
        }
        delay = .25f;
    }

    private void LateUpdate()
    {
        if (!playerCamera) { enabled = false; return; }
        Vector3 pos = playerCamera.transform.position;
        float dt = Time.deltaTime;
        moving = Vector3.ProjectOnPlane(pos - previousPosition, Vector3.up).sqrMagnitude > .01f*dt*dt;
        previousPosition = pos;
        // 任務結算後仍可自由參觀，效果的生命週期只跟隨模式。
        baseWeight = Mathf.MoveTowards(baseWeight, 1f, dt / Mathf.Max(.05f, fadeIn));
        bool dialogue = DialogueManager.IsDialogueOpen;
        bool catching = Catching;
        bool blocked = Blocked;
        bool suspend = blocked || dialogue || catching;
        if (!blocked) UpdateWarp(dialogue, catching, dt);
        float oldRate = MotionRate;
        if (suspend)
        {
            playing = false;
            delay = firstEventDelay;
            strength = 0;
        }
        else
        {
            if (!playing && (delay -= dt) <= 0) BeginNext();
            if (playing)
            {
                elapsed += dt;
                float total = fadeIn + hold + fadeOut;
                strength = Mathf.SmoothStep(0,1,Mathf.Min(elapsed / Mathf.Max(.05f,fadeIn),
                    (total-elapsed) / Mathf.Max(.05f,fadeOut)));
                if (elapsed >= total) { playing = false; delay = Sample(cooldown); }
            }
        }
        if (oldRate != 1 || MotionRate != 1) SetRate(MotionRate);
        UpdateGaze(suspend, dt);
    }

    private void UpdateWarp(bool dialogue, bool catching, float dt)
    {
        bool interacting = dialogue || catching;
        interactionBlend = Mathf.MoveTowards(interactionBlend, interacting ? 1f : 0f,
            dt / Mathf.Max(.05f, interacting ? fadeOut : fadeIn));
        if (!enableWarp)
        {
            warpTime = warpStrength = 0;
            return;
        }
        phase += dt * warpSpeed;
        float peak = Mathf.Max(.1f, warpSeconds);
        warpTime = Mathf.Repeat(warpTime + dt, peak + Mathf.Max(0, warpRestSeconds));
        // 保持波形與週期連續，互動期間只改變振幅，避免緩和期再次削弱形變。
        float target = catching ? ballWarpStrength : dialogue ? dialogueWarpStrength :
            (warpTime < peak ? 1f : warpBaseline);
        float duration = target > warpStrength ? fadeIn : fadeOut;
        warpStrength = Mathf.MoveTowards(warpStrength, target, dt / Mathf.Max(.05f, duration));
    }

    private void UpdateGaze(bool suspend, float dt)
    {
        bool focus = false;
        Transform eye = playerCamera.transform;
        if (!suspend && enableFixation && !moving && Level(Effect.Blur) == 0 &&
            Physics.Raycast(eye.position,eye.forward,out var hit,gazeDistance,gazeLayers,QueryTriggerInteraction.Ignore))
        {
            if (lookTarget != hit.collider || Vector3.Dot(lookDirection,eye.forward) < .997f)
            {
                lookTarget = hit.collider;
                lookDirection = eye.forward;
                gazeTime = 0;
            }
            gazeTime += dt;
            focus = gazeTime >= fixationSeconds;
        }
        else { lookTarget = null; gazeTime = 0; }
        fixation = suspend ? 0 : Mathf.MoveTowards(fixation,focus ? 1 : 0,dt / Mathf.Max(.05f,focus ? fadeIn : fadeOut));
    }

    private void RenderEye(ScriptableRenderContext context, Camera eye)
    {
        if (Blocked || !material || eye.cameraType != CameraType.Game) return;
        var modes = GameModeManager.Instance;
        var right = modes ? modes.RightEyeCamera : null;
        if (eye != playerCamera && eye != right) return;
        float amount = right ? vrVisualStrength : 1f;
        amount *= baseWeight;
        if (amount <= .001f) return;
        float contrast = contrastLoss * Mathf.Lerp(1f, .25f, interactionBlend);
        material.SetVector("_Focus", new Vector4(blurPixels * Level(Effect.Blur),
            peripheralPixels * fixation, clearRadius, contrast));
        material.SetVector("_Wave", new Vector4(warpAmount * warpStrength, phase, eye.aspect, amount));
        eye.GetUniversalAdditionalCameraData().scriptableRenderer?.EnqueuePass(pass);
    }
}
