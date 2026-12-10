using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using UnityEngine.Events;

public class DarkFigurePursuer : MonoBehaviour
{
    [Header("1. 平時隱藏與現身設定")]
    [Tooltip("勾選後，遊戲一啟動會自動隱藏模型與碰撞體，直到終局事件觸發才現身")]
    public bool hideOnStart = true;
    [Tooltip("盯視玩家視線的瞄準高度偏移（預設 1.45 公尺，對準黑影頭部/胸口）")]
    public float gazeAnchorHeight = 1.45f;

    [Header("2. 追擊移動設定（對話結束後啟動）")]
    [Tooltip("黑影追擊玩家的移動速度（公尺/秒）")]
    public float chaseSpeed = 3.6f;
    [Tooltip("黑影轉向玩家的旋轉速度")]
    public float turnSpeed = 8.0f;
    [Tooltip("判定「碰到玩家」的距離半徑（公尺，即使沒有 Trigger Collider 也能精準觸發）")]
    public float catchDistance = 1.15f;
    [Tooltip("若尚未設定 Animator Controller，追擊時是否加入詭異的漂浮起伏感")]
    public bool enableEerieHoverWhenNoAnimator = true;

    [Header("3. 碰觸玩家後的「黑畫面 ＋ 依序播放音效清單」設定")]
    [Tooltip("碰到玩家進入黑畫面後，從上往下依序播放的音效清單（全部播完後才會觸發下方完成事件）")]
    public List<AudioClip> catchSoundSequence = new List<AudioClip>();
    [Range(0f, 1f)]
    public float catchSoundVolume = 1.0f;
    [Tooltip("清單中每一段音效之間的間隔停頓秒數（0 = 緊接播放）")]
    [Range(0f, 3.0f)]
    public float delayBetweenClips = 0.15f;
    [Tooltip("畫面變全黑的時間（0 = 瞬間全黑，0.15 = 極快速閃黑）")]
    [Range(0f, 1.0f)]
    public float blackoutFadeDuration = 0.05f;
    [Tooltip("若音效清單總長度較短或為空時，黑畫面至少維持的秒數")]
    public float minHoldBlackoutSeconds = 1.5f;

    [Header("4. 選填：Animator 動畫參數名稱（僅使用 Bool / Trigger，不使用 Speed Float）")]
    [Tooltip("切換追擊狀態的 Bool 參數名稱（留空則不設定）")]
    public string isChasingBoolParam = "IsChasing";
    [Tooltip("開始追擊瞬間觸發的 Trigger 參數名稱（留空則不觸發）")]
    public string startChaseTriggerParam = "";

    [Header("5. 音效清單全部播完後觸發的動作（例如回到主選單或開啟結算面板）")]
    public UnityEvent onCaughtSequenceFinished;

    private Transform playerRoot;
    private NavMeshAgent navAgent;
    private Animator animator;
    private Renderer[] cachedRenderers;
    private Collider[] cachedColliders;
    private AudioSource catchAudioSource;

    private bool isAppeared = false;
    private bool isChasing = false;
    private bool hasCaughtPlayer = false;
    private float baseModelY;

    /// <summary>
    /// 取得黑影視線瞄準的世界座標（dark_figure 座標加上視線高度偏移）
    /// </summary>
    public Vector3 GazeWorldPosition => transform.position + Vector3.up * gazeAnchorHeight;

    void Awake()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        cachedColliders = GetComponentsInChildren<Collider>(true);
        navAgent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>(true);
        baseModelY = transform.position.y;

        catchAudioSource = gameObject.AddComponent<AudioSource>();
        catchAudioSource.playOnAwake = false;
        catchAudioSource.loop = false;
        catchAudioSource.spatialBlend = 0f;

        LocatePlayer();

        if (hideOnStart)
        {
            SetFigureVisible(false);
        }
    }

    private void LocatePlayer()
    {
        if (playerRoot == null)
        {
            CharacterController cc = FindAnyObjectByType<CharacterController>();
            if (cc != null) playerRoot = cc.transform;
        }
    }

    public void SetFigureVisible(bool visible)
    {
        isAppeared = visible;

        if (cachedRenderers != null)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                if (cachedRenderers[i] != null)
                    cachedRenderers[i].enabled = visible;
            }
        }

        if (cachedColliders != null)
        {
            for (int i = 0; i < cachedColliders.Length; i++)
            {
                if (cachedColliders[i] != null)
                {
                    cachedColliders[i].enabled = visible;
                    if (visible) cachedColliders[i].isTrigger = true;
                }
            }
        }

        if (navAgent != null)
        {
            navAgent.enabled = visible;
        }
    }

    public void AppearAndStare()
    {
        LocatePlayer();
        hasCaughtPlayer = false;
        isChasing = false;
        baseModelY = transform.position.y;

        SetFigureVisible(true);
        FacePlayerImmediately();
        UpdateAnimatorChasingState(false, fireTrigger: false);
    }

    public void StartChasingPlayer()
    {
        if (!isAppeared)
            AppearAndStare();

        isChasing = true;

        if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.speed = chaseSpeed;
            navAgent.angularSpeed = 360f;
            navAgent.stoppingDistance = 0.2f;
            navAgent.isStopped = false;
        }

        UpdateAnimatorChasingState(true, fireTrigger: true);
    }

    void Update()
    {
        if (!isAppeared || hasCaughtPlayer) return;

        if (playerRoot == null)
        {
            LocatePlayer();
            if (playerRoot == null) return;
        }

        if (!isChasing)
        {
            SmoothFacePlayer();
            return;
        }

        MoveTowardsPlayer();
        CheckPlayerCaughtByDistance();
    }

    private void FacePlayerImmediately()
    {
        if (playerRoot == null) return;
        Vector3 dir = playerRoot.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    private void SmoothFacePlayer()
    {
        Vector3 dir = playerRoot.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
        }
    }

    private void MoveTowardsPlayer()
    {
        SmoothFacePlayer();

        if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.speed = chaseSpeed;
            navAgent.SetDestination(playerRoot.position);
        }
        else
        {
            Vector3 targetPos = new Vector3(playerRoot.position.x, baseModelY, playerRoot.position.z);
            Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPos, chaseSpeed * Time.deltaTime);

            if (enableEerieHoverWhenNoAnimator && (animator == null || animator.runtimeAnimatorController == null))
            {
                nextPos.y = baseModelY + Mathf.Sin(Time.time * 5.5f) * 0.06f;
            }

            transform.position = nextPos;
        }
    }

    private void CheckPlayerCaughtByDistance()
    {
        Vector3 a = new Vector3(transform.position.x, 0f, transform.position.z);
        Vector3 b = new Vector3(playerRoot.position.x, 0f, playerRoot.position.z);
        float dist = Vector3.Distance(a, b);

        if (dist <= catchDistance)
        {
            TriggerCatchBlackout();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!isAppeared || !isChasing || hasCaughtPlayer) return;

        if (other.CompareTag("Player") ||
            other.GetComponentInParent<CharacterController>() != null)
        {
            TriggerCatchBlackout();
        }
    }

    public void TriggerCatchBlackout()
    {
        if (hasCaughtPlayer) return;
        hasCaughtPlayer = true;
        isChasing = false;

        if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.isStopped = true;
        }

        UpdateAnimatorChasingState(false, fireTrigger: false);
        StartCoroutine(BlackoutAndSoundSequenceRoutine());
    }

    private IEnumerator BlackoutAndSoundSequenceRoutine()
    {
        float sequenceStartTime = Time.unscaledTime;

        if (DialogueManager.Instance != null && DialogueManager.IsDialogueOpen)
        {
            DialogueManager.Instance.CloseDialogue();
        }

        if (PerceptualAudioManager.Instance != null)
        {
            PerceptualAudioManager.Instance.MuteParanoidWhispers();
            PerceptualAudioManager.Instance.StopNpcVoice();
        }

        if (playerRoot != null)
        {
            MonoBehaviour[] scripts = playerRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < scripts.Length; i++)
            {
                if (scripts[i] != null && scripts[i].enabled)
                {
                    string n = scripts[i].GetType().Name;
                    if (n.Contains("Movement") || n.Contains("Look") || n.Contains("Controller"))
                        scripts[i].enabled = false;
                }
            }
        }

        GameObject blackoutCanvasObj = new GameObject("ParanoidCatchBlackoutCanvas");
        Canvas canvas = blackoutCanvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;
        blackoutCanvasObj.AddComponent<CanvasScaler>();

        GameObject panelObj = new GameObject("BlackoutPanel");
        panelObj.transform.SetParent(blackoutCanvasObj.transform, false);
        RectTransform rect = panelObj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image blackImg = panelObj.AddComponent<Image>();
        blackImg.color = new Color(0f, 0f, 0f, blackoutFadeDuration <= 0.01f ? 1f : 0f);
        blackImg.raycastTarget = true;

        if (blackoutFadeDuration > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < blackoutFadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(elapsed / blackoutFadeDuration);
                blackImg.color = new Color(0f, 0f, 0f, a);
                yield return null;
            }
            blackImg.color = Color.black;
        }

        if (catchAudioSource != null && catchSoundSequence != null && catchSoundSequence.Count > 0)
        {
            bool hasPlayedAnyClip = false;

            for (int i = 0; i < catchSoundSequence.Count; i++)
            {
                AudioClip clip = catchSoundSequence[i];
                if (clip == null) continue;

                if (hasPlayedAnyClip && delayBetweenClips > 0f)
                {
                    yield return new WaitForSecondsRealtime(delayBetweenClips);
                }

                catchAudioSource.clip = clip;
                catchAudioSource.volume = catchSoundVolume;
                catchAudioSource.Play();
                hasPlayedAnyClip = true;

                yield return new WaitForSecondsRealtime(clip.length);
            }
        }

        float totalElapsed = Time.unscaledTime - sequenceStartTime;
        if (totalElapsed < minHoldBlackoutSeconds)
        {
            yield return new WaitForSecondsRealtime(minHoldBlackoutSeconds - totalElapsed);
        }

        onCaughtSequenceFinished?.Invoke();
    }

    private void UpdateAnimatorChasingState(bool chasing, bool fireTrigger)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        foreach (var param in animator.parameters)
        {
            if (!string.IsNullOrEmpty(isChasingBoolParam) &&
                param.name == isChasingBoolParam &&
                param.type == AnimatorControllerParameterType.Bool)
            {
                animator.SetBool(isChasingBoolParam, chasing);
            }
            else if (fireTrigger &&
                     !string.IsNullOrEmpty(startChaseTriggerParam) &&
                     param.name == startChaseTriggerParam &&
                     param.type == AnimatorControllerParameterType.Trigger)
            {
                animator.ResetTrigger(startChaseTriggerParam);
                animator.SetTrigger(startChaseTriggerParam);
            }
        }
    }
}