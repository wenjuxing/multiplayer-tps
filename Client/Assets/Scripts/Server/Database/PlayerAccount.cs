// 表示 player_account 表中的一条玩家账号记录。
using System;

internal sealed class PlayerAccount {
    // 账号主键，对应 id。
    public long Id { get; set; }

    // 登录用户名，对应 username。
    public string Username { get; set; }

    // 已哈希的凭据，对应 password_hash。
    public string PasswordHash { get; set; }

    // 账号创建时间，对应 created_at。
    public DateTime CreatedAt { get; set; }
}
