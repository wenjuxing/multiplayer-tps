// 在本地玩家生成和离开时通过事件中心通知界面模块
using Mirror;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LocalPlayerSessionReporter : NetworkBehaviour {
    // 是否已经发布过本地玩家出现事件，防止重复通知
    private bool reportedSpawned;

    // 客户端生成对象时，为本地玩家发布出现事件
    public override void OnStartClient() {
        base.OnStartClient();

        // 只有本地玩家需要通知，其他玩家不触发
        if (!isLocalPlayer || reportedSpawned)
            return;

        reportedSpawned = true;
        EventCenter.Publish(new LocalPlayerSpawnedEvent(netId));
    }

    // 对象在客户端停止时，为本地玩家发布离开事件
    public override void OnStopClient() {
        // Mirror 会在调用 OnStopClient 之后才清除本地玩家标记
        if (isLocalPlayer && reportedSpawned) {
            reportedSpawned = false;
            EventCenter.Publish(new LocalPlayerDespawnedEvent(netId));
        }

        base.OnStopClient();
    }
}
