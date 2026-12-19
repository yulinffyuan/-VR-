using UnityEngine;
using UnityEngine.AI;

// 模式 9 專用。閒晃時沿用展間的遊走路線，玩家邀請後才接管同一個 Agent。
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NPCCompanionController : MonoBehaviour
{
    private enum State { Wandering, Following, Staying }
    private State state;
    private Transform player;
    private Vector3 groupCenter;
    private Animator anim;
    private NavMeshAgent agent;
    private ChatGPTWanderAvoidance wander;
    private ParanoidDialogueDatabase.Route route;
    private NavMeshPath path;
    private float replanAt, glanceUntil;
    private bool noticed, inConversation;
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly int Talking = Animator.StringToHash("IsTalking");
    private static readonly int Idle = Animator.StringToHash("Base Layer.idle");
    private string activeTrigger;

    internal void Initialize(Transform target, Vector3 group, ParanoidDialogueDatabase.Route settings)
    {
        player = target;
        groupCenter = group;
        route = settings;
        agent = GetComponent<NavMeshAgent>();
        anim = GetComponent<Animator>();
        wander = GetComponent<ChatGPTWanderAvoidance>();
        path = new NavMeshPath();
    }

    // 由互動開始到整段對話及選項關閉，包含玩家發言和沉默的時間。
    internal void BeginConversation()
    {
        inConversation = true;
        noticed = true;
        glanceUntil = 0;
        PauseMovement();
    }

    internal void Speak(bool on, string trigger = null)
    {
        if (!anim) return;
        if (activeTrigger != null) anim.ResetTrigger(activeTrigger);
        activeTrigger = on && GroupConversationController.HasTrigger(anim, trigger) ? trigger : null;
        // 指定手勢時不啟動舊的 walk → speak，避免它蓋過當句動作。
        anim.SetBool(Talking, on && activeTrigger == null);
        if (activeTrigger != null) anim.SetTrigger(activeTrigger);
        if (!on && anim.HasState(0, Idle)) anim.CrossFadeInFixedTime(Idle, .12f, 0);
    }

    internal void StartFollowing()
    {
        state = State.Following;
        inConversation = false;
        if (agent.isOnNavMesh) agent.ResetPath();
        PauseMovement();
        agent.autoRepath = true;
        agent.stoppingDistance = .22f;
        agent.acceleration = 18;
        replanAt = 0;
    }

    internal void StayWithGroup()
    {
        state = State.Staying;
        inConversation = false;
        noticed = true;
        glanceUntil = 0;
        // ResetPath 會解除停止狀態，先清除路徑再固定站位。
        if (agent.isOnNavMesh) agent.ResetPath();
        PauseMovement();
    }

    private void PauseMovement()
    {
        if (wander && wander.enabled) wander.enabled = false;
        if (agent.isOnNavMesh && !agent.isStopped)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
        agent.updateRotation = false;
        if (anim) anim.SetFloat(Speed, 0);
    }

    internal static float Distance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
    internal bool Alongside => player && Distance(transform.position, player.position) <= route.follow + 1.3f;

    private void Update()
    {
        if (!player || Time.timeScale <= 0 || PauseMenuManager.IsMenuOpen) return;
        float distance = Distance(transform.position, player.position);
        if (state == State.Following)
        {
            FollowPlayer(distance);
            return;
        }

        if (!DialogueManager.IsDialogueOpen) inConversation = false;
        // 每次靠近只回頭一次。多留半公尺，避免玩家停在邊界時反覆觸發。
        if (distance > route.notice + .5f)
        {
            noticed = false;
            glanceUntil = 0;
        }
        bool near = distance <= route.notice;
        if (near && !noticed && !inConversation)
        {
            noticed = true;
            glanceUntil = Time.time + route.glanceSeconds;
        }

        if (inConversation || (near && Time.time < glanceUntil))
        {
            PauseMovement();
            Face(player.position);
        }
        else if (state == State.Staying)
        {
            // 到達後只朝小組站好，任務結束也不恢復閒晃或追蹤玩家。
            Face(groupCenter);
        }
        else if (wander && !wander.enabled)
        {
            // 保留先前的路徑，選擇「先休息」也能繼續在展間走動。
            agent.updateRotation = true;
            if (agent.isOnNavMesh) agent.isStopped = false;
            wander.enabled = true;
        }
    }

    private void Face(Vector3 target)
    {
        Vector3 direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (direction.sqrMagnitude < .01f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 5 * Time.deltaTime);
    }

    private void FollowPlayer(float distance)
    {
        if (!agent.isOnNavMesh) return;
        bool stop = DialogueManager.IsDialogueOpen || (distance < route.follow + .3f && distance > .65f);
        agent.isStopped = stop;
        if (!stop && Time.time >= replanAt)
        {
            replanAt = Time.time + .18f;
            agent.speed = Mathf.Lerp(2.4f, route.speed, Mathf.InverseLerp(1.5f, 5f, distance));
            var side = (player.right * .64f - player.forward * .77f) * route.follow;
            // 轉角或落後時沿可行路徑追上，不把同學傳送到玩家身邊。
            if (NavMesh.SamplePosition(player.position + side, out var hit, 1.3f, agent.areaMask) &&
                agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
                agent.SetPath(path);
            else if (NavMesh.SamplePosition(player.position, out hit, 2, agent.areaMask))
                agent.SetDestination(hit.position);
        }
        if (anim) anim.SetFloat(Speed, stop ? 0 : agent.velocity.magnitude, .13f, Time.deltaTime);
        Face(player.position);
    }
}
