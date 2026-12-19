// 表示创建玩家账号的存储结果。
namespace FPSGame.Server.Accounts
{
    // 账号写入结果，用于区分成功与用户名重复。
    public enum CreateAccountResult
    {
        // 账号已成功写入。
        Created,
        // 用户名已存在，未写入新账号。
        DuplicateUsername
    }
}
