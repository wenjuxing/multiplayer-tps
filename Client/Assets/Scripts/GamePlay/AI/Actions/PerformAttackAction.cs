// 执行面向目标并调用攻击策略的叶子动作节点，同时触发攻击动画
using System;
using UnityEngine;

public class PerformAttackAction : BTNode {
    // 攻击策略引用
    private readonly IAttackBehaviour attackBehaviour;

    // 构造近战攻击动作节点
    public PerformAttackAction(IAttackBehaviour attackBehaviour) {
        this.attackBehaviour = attackBehaviour;
    }

    // 停止移动并标记需要持续面向目标，执行攻击判定与攻击动画触发
    public override NodeState OnUpdate(Blackboard blackboard) {
        if (attackBehaviour == null) {
            return NodeState.Failure;
        }

        // 校验执行者与目标引用
        if (!blackboard.TryGet("SelfTransform", out Transform self) || self == null ||
            !blackboard.TryGet("Target", out Transform target) || target == null) {
            return NodeState.Failure;
        }

        // 目标离开攻击范围时主动结束分支，让根选择器重新评估并交还追击分支
        float sqrDistance = (target.position - self.position).sqrMagnitude;
        if (sqrDistance > attackBehaviour.AttackRange * attackBehaviour.AttackRange) {
            return NodeState.Failure;
        }

        // 停止寻路代理位移，并通知控制器在渲染帧保持平滑朝向目标
        if (blackboard.TryGet("Agent", out UnityEngine.AI.NavMeshAgent agent) && agent != null && agent.isOnNavMesh) {
            agent.isStopped = true;
        }
        blackboard.Set("ShouldFaceTarget", true);

        // 获取网络身份 ID 并执行攻击，攻击冷却就绪时同步触发动画
        uint attackerNetId = blackboard.Get<uint>("NetId", 0);
        if (attackBehaviour.CanAttack(self, target)) {
            attackBehaviour.ExecuteAttack(self, target, attackerNetId);

            // 通过黑板注册的回调触发攻击动画（EnemyAIBase.TriggerAttackAnimation 注入）
            Action triggerAnim = blackboard.Get<Action>("TriggerAttackAnim", null);
            triggerAnim?.Invoke();
        }

        return NodeState.Running;
    }

    // 退出攻击动作时恢复导航代理移动并取消朝向锁定
    public override void OnExit(Blackboard blackboard) {
        blackboard.Set("ShouldFaceTarget", false);
        if (blackboard.TryGet("Agent", out UnityEngine.AI.NavMeshAgent agent) && agent != null && agent.isOnNavMesh) {
            agent.isStopped = false;
        }
    }
}
