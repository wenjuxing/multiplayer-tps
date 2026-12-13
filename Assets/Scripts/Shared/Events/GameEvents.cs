// 定义事件中心使用的只读载荷，每个类型描述一种已经发生的游戏事实。
using System;

// 客户端登录成功事件
public readonly struct LoginSucceededEvent {
}

// 客户端登录失败事件，携带失败码和可展示的消息
public readonly struct LoginFailedEvent {
    // 服务端返回的失败码
    public byte Code { get; }
    // 可直接显示给玩家的失败说明
    public string Message { get; }

    // 记录失败原因
    public LoginFailedEvent(byte code, string message) {
        Code = code;
        Message = message;
    }
}

// 客户端注册成功事件
public readonly struct RegisterSucceededEvent {
}

// 客户端注册失败事件，携带失败码和可展示的消息
public readonly struct RegisterFailedEvent {
    // 服务端返回的失败码
    public byte Code { get; }
    // 可直接显示给玩家的失败说明
    public string Message { get; }

    // 记录失败原因
    public RegisterFailedEvent(byte code, string message) {
        Code = code;
        Message = message;
    }
}

// 本地玩家进入对局事件
public readonly struct LocalPlayerSpawnedEvent {
    // 本地玩家的网络标识
    public uint NetId { get; }

    // 记录进入对局的本地玩家
    public LocalPlayerSpawnedEvent(uint netId) {
        NetId = netId;
    }
}

// 本地玩家离开对局事件
public readonly struct LocalPlayerDespawnedEvent {
    // 离开对局的本地玩家网络标识
    public uint NetId { get; }

    // 记录离开对局的本地玩家
    public LocalPlayerDespawnedEvent(uint netId) {
        NetId = netId;
    }
}

// 敌人死亡事件
public readonly struct EnemyDiedEvent {
    // 死亡敌人的网络标识
    public uint NetId { get; }
    // 死亡敌人的目录 ID
    public string EnemyId { get; }

    // 记录死亡的敌人
    public EnemyDiedEvent(uint netId, string enemyId) {
        NetId = netId;
        EnemyId = enemyId;
    }
}
