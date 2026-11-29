// 敌人网络实体控制器，负责管理行为树生命周期、感知系统、动画参数驱动与客户端状态镜像
using Mirror;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(EnemyHealth))]
public class EnemyAI : NetworkBehaviour {
    // 巡逻与感知半径参数
    [Header("AI Settings")]
    [SerializeField] private float detectionRadius = 10f;
    [SerializeField] private float chaseRadius = 18f;
    [SerializeField] private float patrolRadius = 12f;
    [SerializeField] private float patrolWaitTime = 2.5f;
    // 行为树固定决策间隔（秒），默认 10Hz 以解耦渲染帧率波动
    [SerializeField] private float tickInterval = 0.1f;

    // 近战攻击配置
    [Header("Combat Settings")]
    [SerializeField] private MeleeAttackBehaviour meleeAttack = new MeleeAttackBehaviour(2f, 1.5f, 20);

    // 引用组件
    private NavMeshAgent agent;
    private EnemyHealth health;
    // 动画组件引用
    private Animator animator;
    private NetworkAnimator networkAnimator;

    // 动画参数哈希，避免每帧字符串查找
    private static readonly int WalkingHash = Animator.StringToHash("Walking");
    private static readonly int DeathHash = Animator.StringToHash("Death");
    private static readonly int AttackHash = Animator.StringToHash("Attack");

    // 纯 C# 行为树与黑板
    private Blackboard blackboard;
    private BTNode behaviorTreeRoot;

    // 记录敌人是否已阵亡
    private bool isDead = false;
    // 固定频率决策累加器
    private float tickTimer = 0f;
    // 缓存感知扫描检测数组
    private readonly Collider[] hitColliders = new Collider[16];

    // 初始化基础组件引用
    private void Awake() {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<EnemyHealth>();
        // 在根节点查找 Animator 和 NetworkAnimator
        animator = GetComponent<Animator>();
        networkAnimator = GetComponent<NetworkAnimator>();
    }

    // 服务端启动时初始化行为树与寻路代理
    public override void OnStartServer() {
        base.OnStartServer();

        // 记录出生点并在服务端启用导航代理
        agent.enabled = true;
        isDead = false;
        float safeInterval = Mathf.Max(0.02f, tickInterval);
        // 加入随机初始偏移实现多 AI 错峰 Tick，防止同帧扎堆触发物理扫描
        tickTimer = Random.Range(0f, safeInterval);

        // 初始化黑板数据
        blackboard = new Blackboard();
        blackboard.Set("SelfTransform", transform);
        blackboard.Set("Agent", agent);
        blackboard.Set("SpawnPoint", transform.position);
        blackboard.Set("NetId", netId);
        blackboard.Set("DeltaTime", safeInterval);
        // 注册动画触发回调，供子节点通过黑板触发攻击动画
        blackboard.Set<System.Action>("TriggerAttackAnim", TriggerAttackAnimation);

        // 构建敌人行为树结构
        BuildBehaviorTree();

        // 监听死亡事件
        health.Death += OnServerDeath;
    }

    // 客户端启动时禁用导航代理
    public override void OnStartClient() {
        base.OnStartClient();

        // 非 Host 的纯客户端禁用导航位移运算
        if (!isServer) {
            agent.enabled = false;
        }
    }

    // 组装行为树分支（攻击、追击、巡逻）
    private void BuildBehaviorTree() {
        // 1. 攻击分支：有目标 -> 在射程内 -> 执行攻击
        Sequence attackSequence = new Sequence(
            new HasTargetCondition(),
            new InAttackRangeCondition(meleeAttack),
            new PerformAttackAction(meleeAttack)
        );

        // 2. 追击分支：有目标 -> 逼近目标
        Sequence chaseSequence = new Sequence(
            new HasTargetCondition(),
            new ChaseTargetAction()
        );

        // 3. 巡逻分支：无目标或脱战时随机游走
        Sequence patrolSequence = new Sequence(
            new RandomPatrolAction(patrolRadius, patrolWaitTime)
        );

        // 根节点为优先级选择器
        behaviorTreeRoot = new Selector(attackSequence, chaseSequence, patrolSequence);
    }

    // 服务端帧循环：连续朝向表现每帧插值，行为决策按固定时间步长执行，动画状态每帧同步
    private void Update() {
        // 仅在服务端且存活状态下驱动 AI
        if (!isServer || isDead || behaviorTreeRoot == null) {
            return;
        }

        // 连续表现（如攻击时平滑转向目标）保留在渲染帧以保证转身流畅
        UpdateContinuousFacing();

        // 固定步长累加器：使感知扫描与行为树决策独立于帧率波动
        float safeInterval = Mathf.Max(0.02f, tickInterval);
        tickTimer += Time.deltaTime;
        if (tickTimer < safeInterval) {
            // 在每帧同步移动动画，不受决策频率限制
            UpdateWalkingAnimation();
            return;
        }

        // 扣除步长并在卡顿后丢弃多余积累，防止出现连续追帧尖峰
        tickTimer -= safeInterval;
        if (tickTimer >= safeInterval) {
            tickTimer = 0f;
        }

        // 刷新目标
        UpdatePerception();

        // 驱动行为树决策
        behaviorTreeRoot.Tick(blackboard);

        // 每个决策 Tick 后同步移动动画
        UpdateWalkingAnimation();
    }

    // 攻击时朝向目标
    private void UpdateContinuousFacing() {
        if (!blackboard.Get("ShouldFaceTarget", false)) {
            return;
        }

        Transform target = blackboard.Get<Transform>("Target", null);
        if (target == null) {
            return;
        }

        Vector3 direction = target.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f) {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 720f * Time.deltaTime);
        }
    }

    // 更新行走动画
    private void UpdateWalkingAnimation() {
        if (animator == null) return;

        // 代理速度超过阈值则激活行走动画
        bool isWalking = agent.enabled && agent.isOnNavMesh && agent.velocity.sqrMagnitude > 0.01f;
        animator.SetBool(WalkingHash, isWalking);
    }

    // 触发攻击动画
    private void TriggerAttackAnimation() {
        if (networkAnimator != null) {
            networkAnimator.SetTrigger(AttackHash);
        } else if (animator != null) {
            // 无网络同步组件时回退本地触发
            animator.SetTrigger(AttackHash);
        }
    }

    // 检查当前目标是否有效
    private void UpdatePerception() {
        Transform currentTarget = blackboard.Get<Transform>("Target", null);

        // 校验当前目标：超出追击距离或玩家死亡时脱战
        if (currentTarget != null) {
            float sqrDistance = (currentTarget.position - transform.position).sqrMagnitude;
            PlayerHealth targetHealth = currentTarget.GetComponentInParent<PlayerHealth>();

            if (sqrDistance > chaseRadius * chaseRadius || targetHealth == null || targetHealth.Health <= 0) {
                blackboard.Set<Transform>("Target", null);
                currentTarget = null;
            }
        }

        // 如果当前无目标，扫描检测半径范围内的存活玩家
        if (currentTarget == null) {
            Transform nearestPlayer = FindNearestAlivePlayer(detectionRadius);
            if (nearestPlayer != null) {
                blackboard.Set("Target", nearestPlayer);
            }
        }
    }

    // 找到半径内距离最近的玩家
    private Transform FindNearestAlivePlayer(float radius) {
        int count = Physics.OverlapSphereNonAlloc(transform.position, radius, hitColliders);
        Transform closest = null;
        float minSqrDistance = float.MaxValue;

        for (int i = 0; i < count; i++) {
            Collider col = hitColliders[i];
            if (col == null) continue;

            PlayerHealth playerHealth = col.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null && playerHealth.Health > 0) {
                float sqrDist = (playerHealth.transform.position - transform.position).sqrMagnitude;
                if (sqrDist < minSqrDistance) {
                    minSqrDistance = sqrDist;
                    closest = playerHealth.transform;
                }
            }
        }

        return closest;
    }

    // 服务端响应死亡事件
    private void OnServerDeath() {
        isDead = true;

        if (agent != null && agent.isOnNavMesh) {
            agent.isStopped = true;
            agent.enabled = false;
        }

        if (behaviorTreeRoot != null) {
            behaviorTreeRoot.Reset();
        }

        // 关闭行走并激活死亡动画状态
        if (animator != null) {
            animator.SetBool(WalkingHash, false);
            animator.SetBool(DeathHash, true);
        }

        Debug.Log($"[EnemyAI] Enemy netId={netId} 已死亡，AI行为树停止");
    }

    // 清理事件监听
    private void OnDestroy() {
        if (health != null) {
            health.Death -= OnServerDeath;
        }
    }
}
