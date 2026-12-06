// 从环境变量或本地文件读取服务端数据库连接串。
using System;
using System.IO;
using UnityEngine;

internal static class DatabaseConnectionConfig {
    // 直接提供连接串的环境变量。
    private const string ConnectionVariable = "FPSGAME_DB_CONNECTION";
    // 指定连接串文件路径的环境变量。
    private const string FileVariable = "FPSGAME_DB_CONNECTION_FILE";
    // 默认连接串文件名，放在 persistentDataPath 下。
    private const string DefaultFileName = "db_connection.txt";

    // 按环境变量、文件的顺序查找连接串，并返回来源说明。
    internal static string Resolve(out string source) {
        source = null;

        // 优先使用显式连接串。
        string connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (!string.IsNullOrWhiteSpace(connectionString)) {
            source = "环境变量 " + ConnectionVariable;
            return connectionString.Trim();
        }

        // 其次读取配置文件，路径可由环境变量覆盖。
        string path = Environment.GetEnvironmentVariable(FileVariable);
        if (string.IsNullOrWhiteSpace(path))
            path = Path.Combine(Application.persistentDataPath, DefaultFileName);

        try {
            if (!File.Exists(path))
                return null;

            string content = File.ReadAllText(path).Trim();
            if (content.Length == 0)
                return null;

            source = "文件 " + path;
            return content;
        } catch (Exception exception) {
            // 读取失败时只报告路径和错误，不输出文件内容。
            Debug.LogWarning($"[DatabaseConnectionConfig] 读取连接串失败: {path}\n{exception.Message}");
            return null;
        }
    }
}
