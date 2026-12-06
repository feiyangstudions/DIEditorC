using System.Collections.Generic;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole.Scripting;

/// <summary>脚本里的一条命令：去掉注释与首尾空白后的单行文本。</summary>
public sealed class ScriptStatement
{
    /// <summary>命令本身（未拆分参数，交给 CommandLineParser 再拆）。</summary>
    public string Text { get; }

    /// <summary>该命令在脚本里的行号（1 起，按物理行算，便于报错定位）。</summary>
    public int Line { get; }

    public ScriptStatement(string text, int line)
    {
        Text = text ?? string.Empty;
        Line = line;
    }

    public override string ToString() => $"L{Line}: {Text}";
}

/// <summary>
/// 静态便捷入口，内部一律转发到 <see cref="DefaultScriptParser"/>。
/// <para>
/// 解析器本体在 <c>FToolkit.BetterConsole.Util</c> 下（<see cref="IScriptParser"/> /
/// <see cref="DefaultScriptParser"/>），宿主可以换自己的实现；
/// 这里保留静态方法只是为了让旧调用 <c>ScriptParser.Parse(text)</c> 继续可用。
/// </para>
/// </summary>
public static class ScriptParser
{
    /// <summary>当前使用的解析器。默认 <see cref="DefaultScriptParser.Instance"/>，可替换。</summary>
    public static IScriptParser Default { get; set; } = DefaultScriptParser.Instance;

    /// <summary>把脚本文本切成语句列表（已去掉空语句与纯注释）。</summary>
    public static List<ScriptStatement> Parse(string script)
        => new(Default.Parse(script));

    /// <summary>按行切分（等价于只用换行做分隔，不做分号切分）。</summary>
    public static List<ScriptStatement> ParseLines(string script)
        => new(Default.ParseLines(script));

    /// <summary>去掉行内注释（引号内的 # 保留）。</summary>
    public static string StripComment(string line)
        => Default.StripComment(line);
}
