// 定义账号登录与注册的网络消息及结果码。
using Mirror;

// 账号请求的线缆结果码，客户端与服务端使用相同数值。
internal enum AuthResponseCode : byte {
    // 请求成功。
    Success = 0,
    // 输入不符合账号规则。
    InvalidInput = 1,
    // 用户名或密码错误。
    InvalidCredentials = 2,
    // 失败次数过多，暂时锁定。
    Locked = 3,
    // 注册用户名已被占用。
    UsernameTaken = 4,
    // 账号存储不可用。
    ServiceUnavailable = 5
}

// 客户端提交登录凭据。
public struct LoginRequestMessage : NetworkMessage {
    public string Username;
    public string Password;
}

// 服务端返回登录结果。
public struct LoginResponseMessage : NetworkMessage {
    public byte Code;
    public string Message;
}

// 客户端提交注册凭据。
public struct RegisterRequestMessage : NetworkMessage {
    public string Username;
    public string Password;
}

// 服务端返回注册结果。
public struct RegisterResponseMessage : NetworkMessage {
    public byte Code;
    public string Message;
}
