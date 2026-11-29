// 封装条件判断的叶子节点
using System;

public class BTCondition : BTNode {
    // 条件判断委托
    private readonly Func<Blackboard, bool> predicate;

    // 使用判断谓词创建条件节点
    public BTCondition(Func<Blackboard, bool> predicate) {
        this.predicate = predicate;
    }

    // 评估条件是否成立，成立返回 Success，否则返回 Failure
    public override NodeState OnUpdate(Blackboard blackboard) {
        if (predicate == null) {
            return NodeState.Failure;
        }

        return predicate(blackboard) ? NodeState.Success : NodeState.Failure;
    }
}
