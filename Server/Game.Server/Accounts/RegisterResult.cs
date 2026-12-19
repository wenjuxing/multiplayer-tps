// 表示账号注册用例的领域结果。
namespace FPSGame.Server.Accounts
{
    // 注册结果码，供后续注册协议复用。
    public enum RegisterResult
    {
        // 注册成功。
        Success,
        // 用户名或密码不符合规则。
        InvalidInput,
        // 用户名已被占用。
        UsernameTaken,
        // 账号存储不可用。
        ServiceUnavailable
    }
}
