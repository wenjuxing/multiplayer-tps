// 优先级选择器，每轮决策从最高优先级子节点开始重新评估，任一子节点运行中则整体运行中，全部失败才失败
using System.Collections.Generic;

public class Selector : BTNode {
    // 保存子节点列表，索引越小优先级越高
    protected readonly List<BTNode> children = new List<BTNode>();

    // 构造空选择器节点
    public Selector() { }

    // 使用传入子节点列表初始化选择器
    public Selector(params BTNode[] nodes) {
        if (nodes != null) {
            children.AddRange(nodes);
        }
    }

    // 添加子节点
    public Selector AddChild(BTNode node) {
        if (node != null) {
            children.Add(node);
        }
        return this;
    }

    // 每轮从最高优先级开始逐个子节点评估，运行中的低优先级分支可被高优先级分支抢占
    public override NodeState OnUpdate(Blackboard blackboard) {
        // 无子节点时视为失败
        if (children.Count == 0) {
            return NodeState.Failure;
        }

        // 依次尝试子节点，直到出现运行中或成功的分支
        for (int i = 0; i < children.Count; i++) {
            NodeState childState = children[i].Tick(blackboard);

            // 子节点仍在运行，保持整体 Running
            if (childState == NodeState.Running) {
                return NodeState.Running;
            }

            // 任一子节点成功，整体立即成功
            if (childState == NodeState.Success) {
                return NodeState.Success;
            }
        }

        // 所有子节点均失败
        return NodeState.Failure;
    }

    // 退出时重置子节点状态
    public override void OnExit(Blackboard blackboard) {
        for (int i = 0; i < children.Count; i++) {
            children[i].Reset();
        }
    }

    // 重置所有子节点
    public override void Reset() {
        base.Reset();
        for (int i = 0; i < children.Count; i++) {
            children[i].Reset();
        }
    }
}
