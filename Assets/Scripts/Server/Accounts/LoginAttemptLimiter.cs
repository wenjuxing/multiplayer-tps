// 按用户名记录登录失败次数并在阈值内临时锁定。
using System;
using System.Collections.Generic;

internal sealed class LoginAttemptLimiter {
    // 单个用户名在窗口内允许的失败次数。
    private const int MaxFailures = 5;
    // 失败统计窗口。
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(10);
    // 达到阈值后的锁定时长。
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

    // 按规范化用户名保存失败时间和锁定截止时间。
    private readonly Dictionary<string, AttemptState> attempts = new Dictionary<string, AttemptState>();

    // 判断用户名当前是否处于锁定期。
    internal bool IsLocked(string username) {
        DateTime now = DateTime.UtcNow;
        if (!attempts.TryGetValue(username, out AttemptState state))
            return false;

        // 锁定期内直接拒绝。
        if (state.LockedUntilUtc > now)
            return true;

        // 锁定期已过，清理锁定和旧失败记录。
        if (state.LockedUntilUtc != default) {
            state.LockedUntilUtc = default;
            state.Failures.Clear();
        }

        return false;
    }

    // 记录一次登录失败，达到阈值时开始锁定。
    internal void RecordFailure(string username) {
        DateTime now = DateTime.UtcNow;
        if (!attempts.TryGetValue(username, out AttemptState state)) {
            state = new AttemptState();
            attempts[username] = state;
        }

        // 只统计窗口内的失败。
        state.Failures.RemoveAll(time => now - time > FailureWindow);
        state.Failures.Add(now);

        if (state.Failures.Count >= MaxFailures)
            state.LockedUntilUtc = now + LockDuration;
    }

    // 登录成功后清除该用户名的失败记录。
    internal void RecordSuccess(string username) {
        attempts.Remove(username);
    }

    // 保存单个用户名的失败记录。
    private sealed class AttemptState {
        // 窗口内的失败时间。
        internal readonly List<DateTime> Failures = new List<DateTime>();
        // 锁定截止时间；未锁定时为 default。
        internal DateTime LockedUntilUtc;
    }
}
