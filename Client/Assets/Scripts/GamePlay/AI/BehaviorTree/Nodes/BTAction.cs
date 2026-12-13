// 封装执行具体动作的叶子节点
using System;

public class BTAction : BTNode {
    // 委托回调函数
    private readonly Func<Blackboard, NodeState> action;
    private readonly Action<Blackboard> onEnter;
    private readonly Action<Blackboard> onExit;

    // 使用执行函数创建动作节点
    public BTAction(Func<Blackboard, NodeState> action, Action<Blackboard> onEnter = null, Action<Blackboard> onExit = null) {
        this.action = action;
        this.onEnter = onEnter;
        this.onExit = onExit;
    }

    // 进入动作时调用可选的前置处理
    public override void OnEnter(Blackboard blackboard) {
        onEnter?.Invoke(blackboard);
    }

    // 执行动作委托
    public override NodeState OnUpdate(Blackboard blackboard) {
        return action != null ? action(blackboard) : NodeState.Failure;
    }

    // 退出动作时调用可选的后置处理
    public override void OnExit(Blackboard blackboard) {
        onExit?.Invoke(blackboard);
    }
}
