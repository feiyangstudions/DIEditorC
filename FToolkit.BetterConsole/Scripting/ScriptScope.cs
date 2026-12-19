namespace FToolkit.BetterConsole.Scripting;

/// <summary>
/// 脚本执行期间共享的线程内状态。由 <see cref="ScriptRunner{S}"/> 维护，
/// 供 <c>CommandInfo.Invoke</c> 等公共路径判断「当前是否在脚本里」。
/// </summary>
internal static class ScriptScope
{
    /// <summary>当前脚本嵌套深度；0 表示不在脚本里（交互输入）。</summary>
    [System.ThreadStatic] internal static int Depth;

    /// <summary>
    /// 脚本回显被关闭（<c>RunShowPrompt = false</c>）时为 true，
    /// 此时每条命令后不再补那个用于分隔的空行。
    /// </summary>
    [System.ThreadStatic] internal static bool SuppressTrailingBlankLine;
}
