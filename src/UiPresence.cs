namespace SecureLink;

/// <summary>
/// 窗口「在不在」这件事的唯一判据：窗口活着 ⇔ 它最近 5 秒内写过心跳。
///
/// 为什么需要它：窗口是独立进程 —— 命令行不去拉它，它就永远不出现
/// （2026-12-04 控 002 那次桌面空着，就是这个坑）。
/// 命令行据此拦住「没有窗口还起服务」，把「显式忘了开窗口」变成「根本起不来」。
///
/// 心跳路径从状态文件推导：statePath 换，心跳跟着换，
/// 测试用环境变量（SLT_STATE_FILE / RTF_GATE_FILE）与多实例自然隔离。
/// </summary>
public static class UiPresence
{
    /// <summary>心跳文件路径。与状态文件同目录，加固定后缀。</summary>
    public static string HeartbeatPath(string statePath) => statePath + ".ui-heartbeat";

    /// <summary>窗口写心跳。UI 每刷新一次调用一次。</summary>
    public static void Beat(string statePath)
    {
        try
        {
            var p = HeartbeatPath(statePath);
            Directory.CreateDirectory(Path.GetDirectoryName(p) ?? ".");
            File.WriteAllText(p, DateTimeOffset.UtcNow.ToString("O"));
        }
        catch
        {
            // 心跳写不进去不挡 UI 本身；只是让 serve 那边误判窗口不在。
        }
    }

    /// <summary>窗口是否还活着（心跳在 maxAgeSeconds 秒内写过）。</summary>
    public static bool IsFresh(string statePath, int maxAgeSeconds = 5)
    {
        try
        {
            var p = HeartbeatPath(statePath);
            if (!File.Exists(p)) return false;
            var text = File.ReadAllText(p).Trim();
            if (!DateTimeOffset.TryParse(text, out var at)) return false;
            return (DateTimeOffset.UtcNow - at).TotalSeconds <= maxAgeSeconds;
        }
        catch
        {
            return false;
        }
    }
}
