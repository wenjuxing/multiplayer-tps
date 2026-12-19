// 按用户名记录登录失败次数并在阈值内临时锁定。
using System;
using System.Collections.Generic;

namespace FPSGame.Server.Accounts
{
    // 用户名级失败限流器，10 分钟内失败 5 次后锁定 5 分钟。
    public sealed class LoginAttemptLimiter
    {
        // 单个用户名在窗口内允许的失败次数。
        private const int MaxFailures = 5;

        // 失败统计窗口。
        private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(10);

        // 达到阈值后的锁定时长。
        private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

        // 保护失败记录字典，多个连接的登录续体可能在线程池并发访问。
        private readonly object gate = new object();

        // 按规范化用户名保存失败时间和锁定截止时间。
        private readonly Dictionary<string, AttemptState> attempts = new Dictionary<string, AttemptState>();

        // 判断用户名当前是否处于锁定期。
        public bool IsLocked(string username)
        {
            lock (gate)
            {
                var now = DateTime.UtcNow;
                if (!attempts.TryGetValue(username, out var state))
                {
                    return false;
                }

                // 锁定期内直接拒绝。
                if (state.LockedUntilUtc > now)
                {
                    return true;
                }

                // 锁定期已过，清理锁定和旧失败记录。
                if (state.LockedUntilUtc != default)
                {
                    state.LockedUntilUtc = default;
                    state.Failures.Clear();
                }

                return false;
            }
        }

        // 记录一次登录失败，达到阈值时开始锁定。
        public void RecordFailure(string username)
        {
            lock (gate)
            {
                var now = DateTime.UtcNow;
                if (!attempts.TryGetValue(username, out var state))
                {
                    state = new AttemptState();
                    attempts[username] = state;
                }

                // 只统计窗口内的失败。
                state.Failures.RemoveAll(time => now - time > FailureWindow);
                state.Failures.Add(now);

                // 窗口内失败达到阈值后进入锁定期。
                if (state.Failures.Count >= MaxFailures)
                {
                    state.LockedUntilUtc = now + LockDuration;
                }
            }
        }

        // 登录成功后清除该用户名的失败记录。
        public void RecordSuccess(string username)
        {
            lock (gate)
            {
                attempts.Remove(username);
            }
        }

        // 保存单个用户名的失败记录。
        private sealed class AttemptState
        {
            // 窗口内的失败时间。
            public readonly List<DateTime> Failures = new List<DateTime>();

            // 锁定截止时间；未锁定时为 default。
            public DateTime LockedUntilUtc;
        }
    }
}
