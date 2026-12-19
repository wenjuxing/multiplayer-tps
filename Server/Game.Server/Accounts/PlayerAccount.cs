// 表示 player_account 表中的一条玩家账号记录。
using System;

namespace FPSGame.Server.Accounts
{
    // 玩家账号实体，只保存持久化字段，不保存密码原文。
    public sealed class PlayerAccount
    {
        // 账号主键，对应 id。
        public long Id { get; set; }

        // 登录用户名，对应 username。
        public string Username { get; set; } = string.Empty;

        // 已哈希的凭据，对应 password_hash。
        public string PasswordHash { get; set; } = string.Empty;

        // 账号创建时间，对应 created_at。
        public DateTime CreatedAt { get; set; }
    }
}
