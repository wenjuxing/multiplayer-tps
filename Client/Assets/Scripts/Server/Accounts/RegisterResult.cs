// 表示注册用例的结果。
internal enum RegisterResult {
    // 注册成功。
    Success,
    // 用户名或密码不符合规则。
    InvalidInput,
    // 用户名已被占用。
    UsernameTaken,
    // 账号存储不可用。
    ServiceUnavailable
}
