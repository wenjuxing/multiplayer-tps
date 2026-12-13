// 提供行为树各节点共享的数据上下文
using System.Collections.Generic;
using UnityEngine;

public class Blackboard {
    // 存储泛型黑板变量字典
    private readonly Dictionary<string, object> data = new Dictionary<string, object>();

    // 设置或更新黑板中的键值
    public void Set<T>(string key, T value) {
        data[key] = value;
    }

    // 尝试获取指定类型的黑板值
    public bool TryGet<T>(string key, out T value) {
        if (data.TryGetValue(key, out object raw) && raw is T typed) {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    // 获取指定键的值，不存在时返回默认值
    public T Get<T>(string key, T defaultValue = default) {
        return TryGet(key, out T value) ? value : defaultValue;
    }

    // 检查黑板中是否包含指定键
    public bool Has(string key) {
        return data.ContainsKey(key);
    }

    // 移除指定键
    public bool Remove(string key) {
        return data.Remove(key);
    }

    // 清空所有黑板数据
    public void Clear() {
        data.Clear();
    }
}
