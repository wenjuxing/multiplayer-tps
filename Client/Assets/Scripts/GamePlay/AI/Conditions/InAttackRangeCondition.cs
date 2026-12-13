// 判断目标是否处于攻击策略有效射程内的条件节点
using UnityEngine;

public class InAttackRangeCondition : BTNode {
    // 攻击策略引用
    private readonly IAttackBehaviour attackBehaviour;

    // 构造带攻击策略的射程判定节点
    public InAttackRangeCondition(IAttackBehaviour attackBehaviour) {
        this.attackBehaviour = attackBehaviour;
    }

    // 评估目标是否处于攻击范围之内
    public override NodeState OnUpdate(Blackboard blackboard) {
        if (attackBehaviour == null) {
            return NodeState.Failure;
        }

        // 检查自身与目标 Transform
        if (!blackboard.TryGet("SelfTransform", out Transform self) || self == null ||
            !blackboard.TryGet("Target", out Transform target) || target == null) {
            return NodeState.Failure;
        }

        // 计算距离是否在射程内
        float sqrDistance = (target.position - self.position).sqrMagnitude;
        float range = attackBehaviour.AttackRange;
        return sqrDistance <= range * range ? NodeState.Success : NodeState.Failure;
    }
}
