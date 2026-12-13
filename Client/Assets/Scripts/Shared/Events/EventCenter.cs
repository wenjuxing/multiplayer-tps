// 提供进程内强类型事件的订阅、退订和发布，让客户端与服务端模块在不互相引用的前提下响应状态变化。
using System;
using System.Collections.Generic;
using UnityEngine;

public static class EventCenter {
    // 按事件类型缓存分发通道，首次订阅或发布时创建
    private static readonly Dictionary<Type, EventChannel> Channels = new Dictionary<Type, EventChannel>();

    // 进入播放模式时清空静态通道，避免关闭域重载后残留上个会话的订阅者
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetChannels() {
        Channels.Clear();
    }

    // 订阅指定类型事件；同一处理器重复订阅只保留一份
    public static void Subscribe<T>(Action<T> handler) {
        if (handler == null) {
            return;
        }

        GetChannel<T>().Add(handler);
    }

    // 退订指定类型事件
    public static void Unsubscribe<T>(Action<T> handler) {
        if (handler == null) {
            return;
        }

        if (Channels.TryGetValue(typeof(T), out EventChannel channel)) {
            ((EventChannel<T>)channel).Remove(handler);
        }
    }

    // 向当前进程内所有订阅者同步发布事件
    public static void Publish<T>(T evt) {
        if (Channels.TryGetValue(typeof(T), out EventChannel channel)) {
            ((EventChannel<T>)channel).Publish(evt);
        }
    }

    // 取得指定事件类型的通道，没有时创建
    private static EventChannel<T> GetChannel<T>() {
        if (Channels.TryGetValue(typeof(T), out EventChannel channel)) {
            return (EventChannel<T>)channel;
        }

        EventChannel<T> created = new EventChannel<T>();
        Channels[typeof(T)] = created;
        return created;
    }

    // 定义与事件类型无关的通道基类，便于按类型缓存
    private abstract class EventChannel {
    }

    // 保存一种事件类型的订阅者，并在订阅变化时生成发布快照
    private sealed class EventChannel<T> : EventChannel {
        // 当前订阅者列表，用于去重和退订
        private readonly List<Action<T>> handlers = new List<Action<T>>();
        // 发布时遍历的只读快照，避免遍历中订阅或退订影响本次投递
        private Action<T>[] snapshot = Array.Empty<Action<T>>();

        // 添加订阅者并刷新快照
        internal void Add(Action<T> handler) {
            // 同一处理器只保留一份，避免界面或计数被重复调用
            if (handlers.Contains(handler)) {
                return;
            }

            handlers.Add(handler);
            RefreshSnapshot();
        }

        // 移除订阅者并刷新快照
        internal void Remove(Action<T> handler) {
            if (handlers.Remove(handler)) {
                RefreshSnapshot();
            }
        }

        // 依次调用快照中的订阅者，隔离单个订阅者的异常和销毁状态
        internal void Publish(T evt) {
            Action<T>[] current = snapshot;
            for (int i = 0; i < current.Length; i++) {
                Action<T> handler = current[i];

                // 订阅者对象已销毁时跳过并清理，避免后续发布继续调用失效委托
                if (handler.Target is UnityEngine.Object owner && owner == null) {
                    Debug.LogWarning($"[EventCenter] 跳过已销毁的订阅者，事件：{typeof(T).Name}");
                    handlers.Remove(handler);
                    RefreshSnapshot();
                    continue;
                }

                // 单个订阅者失败不影响其余订阅者，记录事件类型和异常后继续
                try {
                    handler(evt);
                } catch (Exception exception) {
                    Debug.LogError($"[EventCenter] 订阅者处理 {typeof(T).Name} 时发生异常");
                    Debug.LogException(exception);
                }
            }
        }

        // 按当前订阅者生成发布快照，发布路径不再分配
        private void RefreshSnapshot() {
            snapshot = handlers.Count == 0 ? Array.Empty<Action<T>>() : handlers.ToArray();
        }
    }
}
