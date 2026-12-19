// 定义账号用户名与密码的共享输入规则，供服务端校验与客户端登录表单使用。
using System;

namespace FPSGame.Shared.Auth
{
    // 保存用户名与密码的长度和字符约束，并提供统一的规范化方法。
    public static class AccountRules
    {
        // 用户名长度下限。
        public const int UsernameMinLength = 3;

        // 用户名长度上限。
        public const int UsernameMaxLength = 32;

        // 密码长度下限。
        public const int PasswordMinLength = 8;

        // 密码长度上限。
        public const int PasswordMaxLength = 64;

        // 判断用户名是否符合长度和字符规则。
        public static bool IsValidUsername(string username)
        {
            // 用户名允许首尾空白，实际校验使用去掉空白后的内容。
            var trimmed = string.IsNullOrEmpty(username) ? string.Empty : username.Trim();
            if (trimmed.Length < UsernameMinLength || trimmed.Length > UsernameMaxLength)
            {
                return false;
            }

            // 只允许英文字母、数字和下划线。
            for (var i = 0; i < trimmed.Length; i++)
            {
                var character = trimmed[i];
                var isValid = (character >= 'a' && character <= 'z') ||
                              (character >= 'A' && character <= 'Z') ||
                              (character >= '0' && character <= '9') ||
                              character == '_';
                if (!isValid)
                {
                    return false;
                }
            }

            return true;
        }

        // 判断密码是否符合长度规则。
        public static bool IsValidPassword(string password)
        {
            return !string.IsNullOrEmpty(password) &&
                   password.Length >= PasswordMinLength &&
                   password.Length <= PasswordMaxLength;
        }

        // 统一用户名的首尾空白和大小写，供存储与查询使用。
        public static string NormalizeUsername(string username)
        {
            return string.IsNullOrEmpty(username) ? string.Empty : username.Trim().ToLowerInvariant();
        }
    }
}
