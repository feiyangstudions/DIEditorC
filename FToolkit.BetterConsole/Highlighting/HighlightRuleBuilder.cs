using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>
/// 用链式写法描述一条条件高亮规则。
/// <para>
/// 例：<c>new HighlightRuleBuilder().ApplyTo("set").ArgumentIndex(1)
/// .If(ctx =&gt; ctx.PreviousArgument == "filename").Highlight("add", "remove").Build()</c>
/// </para>
/// </summary>
public sealed class HighlightRuleBuilder
{
    string? _command;
    bool _commandSet;
    int[]? _indices;
    bool _indexSet;

    readonly List<Func<HighlightContext, bool>> _conditions = new();
    readonly List<Regex> _patterns = new();
    readonly List<string> _words = new();

    /// <summary>
    /// 限定规则生效的命令（大小写不敏感，别名可用）。
    /// 只能调用一次；不调用则表示全局规则——除命令名外的所有位置都生效。
    /// </summary>
    public HighlightRuleBuilder ApplyTo(string command)
    {
        if (_commandSet)
            throw new InvalidOperationException("ApplyTo 只能设置一次。");
        if (string.IsNullOrWhiteSpace(command))
            throw new ArgumentException("命令名不能为空", nameof(command));

        _command = command.Trim();
        _commandSet = true;
        return this;
    }

    /// <summary>
    /// 限定规则生效的参数位置（0 起，-v/--help 这类开关不占位置）。
    /// 只能调用一次；不调用表示任意位置。
    /// </summary>
    public HighlightRuleBuilder ArgumentIndex(params int[] index)
    {
        if (_indexSet)
            throw new InvalidOperationException("ArgumentIndex 只能设置一次。");
        if (index is null || index.Length == 0)
            throw new ArgumentException("至少要给一个参数位置", nameof(index));

        var unique = new List<int>();
        foreach (int i in index)
        {
            if (i < 0) throw new ArgumentOutOfRangeException(nameof(index), "参数位置不能为负数");
            if (!unique.Contains(i)) unique.Add(i);
        }
        unique.Sort();

        _indices = unique.ToArray();
        _indexSet = true;
        return this;
    }

    /// <summary>
    /// 上下文判断。可以设置多次，全部返回 true 才高亮（白名单「全匹配」语义）。
    /// </summary>
    public HighlightRuleBuilder If(Func<HighlightContext, bool> condition)
    {
        if (condition is null) throw new ArgumentNullException(nameof(condition));
        _conditions.Add(condition);
        return this;
    }

    /// <summary>
    /// 正则判断。可以设置多次，全部匹配才高亮。
    /// 默认 IgnoreCase，可用 <see cref="Match(string, RegexOptions)"/> 覆盖。
    /// </summary>
    public HighlightRuleBuilder Match(string pattern)
        => Match(pattern, RegexOptions.IgnoreCase);

    /// <summary>正则判断，并显式指定选项。</summary>
    public HighlightRuleBuilder Match(string pattern, RegexOptions options)
    {
        if (string.IsNullOrEmpty(pattern))
            throw new ArgumentException("正则不能为空", nameof(pattern));

        // 编译失败直接抛出，让宿主在启动阶段发现问题，而不是打字时静默失效。
        _patterns.Add(new Regex(pattern, options, TimeSpan.FromMilliseconds(200)));
        return this;
    }

    /// <summary>
    /// 要着色的字符串白名单，大小写不敏感。
    /// 可以分多次调用累加；完全不调用则不限制词，只要条件成立就全部着色。
    /// </summary>
    public HighlightRuleBuilder Highlight(params string[] args)
    {
        if (args is null || args.Length == 0) return this;

        foreach (string arg in args)
            if (!string.IsNullOrEmpty(arg))
                _words.Add(arg);

        return this;
    }

    /// <summary>
    /// 生成规则对象交给 <c>HighlightSchema.AddWhen</c>。
    /// 这里返回的 <see cref="HighlightRule"/> 只是条件规则的载体，
    /// 真正的颜色由 AddWhen 的参数决定。
    /// </summary>
    public HighlightRule Build()
        => Build(AnsiColor.Default, false);

    /// <summary>生成规则对象，同时带上颜色（AddWhen 的颜色参数仍然优先）。</summary>
    public HighlightRule Build(AnsiColor color, bool bold = false)
    {
        ConditionalHighlightRule conditional = BuildConditional(color, bold);

        return new HighlightRule(
            _words.Count > 0 ? string.Join("|", _words) : "*",
            TokenKind.Highlight,
            color,
            bold,
            conditional);
    }

    /// <summary>把当前配置直接变成一个条件规则对象（保留最终颜色，不做覆盖）。</summary>
    public ConditionalHighlightRule BuildConditional()
        => BuildConditional(AnsiColor.Default, false);

    /// <summary>把当前配置直接变成条件规则对象，并指定颜色。</summary>
    public ConditionalHighlightRule BuildConditional(AnsiColor color, bool bold)
        => new(_command,
               _indices,
               _words.ToArray(),
               _patterns.ToArray(),
               _conditions.ToArray(),
               color,
               bold);
}
