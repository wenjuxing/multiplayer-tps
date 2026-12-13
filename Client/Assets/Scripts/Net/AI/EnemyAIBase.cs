// 敌人 AI 抽象基类，负责通用行为树驱动、感知、寻路、转身与死亡处理，攻击策略由派生类提供
using System.Collections;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(EnemyHealth))]
public abstract class EnemyAIBase : NetworkBehaviour {
    // 巡逻与感知半径参数
    [Header("AI Settings")]
    [SerializeField] private float detectionRadius = 10f;
    [SerializeField] private float chaseRadius = 18f;
    [SerializeField] private float patrolRadius = 12f;
    [SerializeField] private float patrolWaitTime = 2.5f;
    // 行为树固定决策间隔（秒），默认 10Hz 以解耦渲染帧率波动
    [SerializeField] private float tickInterval = 0.1f;

    // 转身控制参数：代理内置旋转已关闭，朝向与降速均由 EnemyAIBase 每帧计算
    [Header("Turning Settings")]
    // 追击与巡逻时朝向移动方向的转速（度/秒）
    [SerializeField] private float moveTurnSpeed = 360f;
    // 攻击时朝向目标的转速（度/秒）
    [SerializeField] private float attackTurnSpeed = 720f;
    // 朝向与移动方向夹角达到该值（度）时，移动速度降到最低比例
    [SerializeField] private float brakeAngle = 90f;
    // 夹角最大时保留的最低速度比例，不为 0 可让转身过程保持走路动画
    [SerializeField] private float minMoveSpeedFactor = 0.2f;

    // 尸体清理设置
    [Header("Death Settings")]
    // 死亡后尸体保留的时间（秒），到时由服务端销毁网络对象
    [SerializeField] private float corpseLifetime = 3f;

    // 引用组件
    private NavMeshAgent agent;
    private EnemyHealth health;
    // 场景配置的代理移动速度，作为转身降速的基准值
    private float baseMoveSpeed;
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

    // 攻击策略由派生类提供，默认行为树的攻击分支会使用该策略
    protected abstract IAttackBehaviour AttackBehaviour { get; }

    // 初始化基础组件引用
    private void Awake() {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<EnemyHealth>();
        // 记录场景中配置的移动速度，转身减速按比例缩放到该基准
        baseMoveSpeed = agent.speed;
        // 在根节点查找 Animator 和 NetworkAnimator
        animator = GetComponent<Animator>();
        networkAnimator = GetComponent<NetworkAnimator>();
    }

    // 服务端启动时初始化行为树与寻路代理，并监听死亡事件
    public sealed override void OnStartServer() {
        base.OnStartServer();

        // 记录出生点并在服务端启用导航代理
        agent.enabled = true;
        // 关闭代理内置旋转，转身统一交给 UpdateFacingAndSpeed 控制
        agent.updateRotation = false;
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

        // 构建行为树，攻击分支由派生类提供的策略决定
        behaviorTreeRoot = BuildBehaviorTree();

        // 监听死亡事件
        health.Death += OnServerDeath;
    }

    // 客户端启动时禁用导航代理
    public sealed override void OnStartClient() {
        base.OnStartClient();

        // 非 Host 的纯客户端禁用导航位移运算
        if (!isServer) {
            agent.enabled = false;
        }
    }

    // 构建默认行为树，派生类可覆写整棵树或单个分支
    protected virtual BTNode BuildBehaviorTree() {
        // 根节点按攻击、追击、巡逻的优先级选择
        return new Selector(BuildAttackBranch(), BuildChaseBranch(), BuildPatrolBranch());
    }

    // 构建攻击分支：有目标 -> 在射程内 -> 执行攻击
    protected virtual BTNode BuildAttackBranch() {
        return new Sequence(
            new HasTargetCondition(),
            new InAttackRangeCondition(AttackBehaviour),
            new PerformAttackAction(AttackBehaviour)
        );
    }

    // 构建追击分支：有目标 -> 逼近目标
    protected virtual BTNode BuildChaseBranch() {
        return new Sequence(
            new HasTargetCondition(),
            new ChaseTargetAction()
        );
    }

    // 构建巡逻分支：无目标或脱战时随机游走
    protected virtual BTNode BuildPatrolBranch() {
        return new Sequence(
            new RandomPatrolAction(patrolRadius, patrolWaitTime)
        );
    }

    // 服务端帧循环：连续朝向表现每帧插值，行为决策按固定时间步长执行，动画状态每帧同步
    private void Update() {
        // 仅在服务端且存活状态下驱动 AI
        if (!isServer || isDead || behaviorTreeRoot == null) {
            return;
        }

        // 连续表现（转身与转身降速）保留在渲染帧以保证动作流畅
        UpdateFacingAndSpeed();

        // 固定步长累加器：使感知扫描与行为树决策独立于帧率波动
        float safeInterval = Mathf.Max(0.02f, tickInterval);
        tickTimer += Time.deltaTime;
        if (tickTimer >= safeInterval) {
            // 扣除步长并在卡顿后丢弃多余积累，防止出现连续追帧尖峰
            tickTimer -= safeInterval;
            if (tickTimer >= safeInterval) {
                tickTimer = 0f;
            }

            // 固定节拍逻辑更新
            LogicUpdate(safeInterval);
        }

        // 行走动画每帧同步一次，不受决策频率限制
        UpdateWalkingAnimation();
    }

    // 固定节拍逻辑更新：刷新目标并按行为树决策，最后交给派生类钩子追加逻辑
    private void LogicUpdate(float step) {
        // 刷新目标
        UpdatePerception();

        // 驱动行为树决策
        behaviorTreeRoot.Tick(blackboard);

        // 派生类追加的固定节拍逻辑
        OnLogicUpdate(step);
    }

    // 固定节拍下的扩展点，派生类可覆写追加逻辑（在感知与行为树之后调用）
    protected virtual void OnLogicUpdate(float step) {
    }

    // 更新攻击和巡逻时的朝向
    private void UpdateFacingAndSpeed() {
        // 攻击时面向目标
        if (blackboard.Get("ShouldFaceTarget", false)) {
            Transform target = blackboard.Get<Transform>("Target", null);
            if (target != null) {
                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;
                TryRotateTowards(toTarget, attackTurnSpeed);
            }
            return;
        }

        // 取代理期望移动方向；降速会令期望速度趋近 0，此时退回路径转向点作为方向参考
        Vector3 moveDirection = agent.desiredVelocity;
        moveDirection.y = 0f;
        if (moveDirection.sqrMagnitude < 0.04f) {
            moveDirection = agent.steeringTarget - transform.position;
            moveDirection.y = 0f;
        }

        // 无有效移动方向时保持朝向并恢复基准速度
        if (!TryRotateTowards(moveDirection, moveTurnSpeed)) {
            agent.speed = baseMoveSpeed;
            return;
        }

        // 夹角越大移动越慢：正对时全速，夹角达到 brakeAngle 时降到最低比例；brakeAngle 下限 1 防止除零
        float angle = Vector3.Angle(transform.forward, moveDirection);
        float speedFactor = Mathf.Lerp(1f, minMoveSpeedFactor, Mathf.Clamp01(angle / Mathf.Max(1f, brakeAngle)));
        agent.speed = baseMoveSpeed * speedFactor;
    }

    // 朝指定水平方向平滑旋转
    private bool TryRotateTowards(Vector3 direction, float turnSpeed) {
        // 方向过短时保持当前朝向，避免原点重合时朝向抖动
        if (direction.sqrMagnitude < 0.001f) {
            return false;
        }

        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.deltaTime);
        return true;
    }

    // 更新行走动画
    private void UpdateWalkingAnimation() {
        if (animator == null) return;

        // 代理速度超过阈值则激活行走动画
        bool isWalking = agent.enabled && agent.isOnNavMesh && agent.velocity.sqrMagnitude > 0.01f;
        animator.SetBool(WalkingHash, isWalking);
    }

    // 触发攻击动画，派生类可覆写为其他表现
    protected virtual void TriggerAttackAnimation() {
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

    // 服务端响应死亡事件，派生类可覆写追加表现
    protected virtual void OnServerDeath() {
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

        // 延迟移除尸体，客户端随网络销毁同步消失
        StartCoroutine(DestroyCorpseAfterDelay());
    }

    // 等待尸体保留时间后销毁网络对象
    private IEnumerator DestroyCorpseAfterDelay() {
        yield return new WaitForSeconds(corpseLifetime);
        NetworkServer.Destroy(gameObject);
    }

    // 清理事件监听
    private void OnDestroy() {
        if (health != null) {
            health.Death -= OnServerDeath;
        }
    }
}
