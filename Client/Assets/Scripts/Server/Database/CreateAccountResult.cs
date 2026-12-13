// 表示创建玩家账号的结果。
internal enum CreateAccountResult {
    // 账号已成功写入。
    Created,

    // 用户名已存在，未写入新账号。
    DuplicateUsername
}
