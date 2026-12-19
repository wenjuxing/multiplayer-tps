// 表示账号登录用例的领域结果。
namespace FPSGame.Server.Accounts
{
    // 登录校验结果码，登录处理器按此映射响应错误码。
    public enum LoginResult
    {
        // 登录成功。
        Success,
        // 用户名或密码不符合规则。
        InvalidInput,
        // 用户名不存在或密码错误。
        InvalidCredentials,
        // 用户名处于失败锁定中。
        Locked,
        // 账号存储不可用。
        ServiceUnavailable
    }
}
