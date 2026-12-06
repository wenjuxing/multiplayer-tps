// 定义账号用户名与密码的输入规则。
using System;

internal static class AccountRules {
    // 用户名长度范围。
    internal const int UsernameMinLength = 3;
    internal const int UsernameMaxLength = 32;

    // 密码长度范围。
    internal const int PasswordMinLength = 8;
    internal const int PasswordMaxLength = 64;

    // 判断用户名是否符合长度和字符规则。
    internal static bool IsValidUsername(string username) {
        // 用户名允许首尾空白，实际校验使用去掉空白后的内容。
        string trimmed = username == null ? string.Empty : username.Trim();
        if (trimmed.Length < UsernameMinLength || trimmed.Length > UsernameMaxLength)
            return false;

        // 只允许英文字母、数字和下划线。
        for (int i = 0; i < trimmed.Length; i++) {
            char character = trimmed[i];
            bool isValid = (character >= 'a' && character <= 'z') ||
                (character >= 'A' && character <= 'Z') ||
                (character >= '0' && character <= '9') ||
                character == '_';
            if (!isValid)
                return false;
        }

        return true;
    }

    // 判断密码是否符合长度规则。
    internal static bool IsValidPassword(string password) {
        return !string.IsNullOrEmpty(password) &&
            password.Length >= PasswordMinLength &&
            password.Length <= PasswordMaxLength;
    }

    // 统一用户名的首尾空白和大小写，供存储与查询使用。
    internal static string NormalizeUsername(string username) {
        return username == null ? string.Empty : username.Trim().ToLowerInvariant();
    }
}
