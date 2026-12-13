// 判断黑板中是否存在有效攻击目标的条件节点
using UnityEngine;

public class HasTargetCondition : BTNode {
    // 评估黑板中是否存在存活目标
    public override NodeState OnUpdate(Blackboard blackboard) {
        if (!blackboard.TryGet("Target", out Transform target) || target == null) {
            return NodeState.Failure;
        }

        // 检查目标玩家是否存活
        PlayerHealth health = target.GetComponentInParent<PlayerHealth>();
        if (health != null && health.Health <= 0) {
            return NodeState.Failure;
        }

        return NodeState.Success;
    }
}
