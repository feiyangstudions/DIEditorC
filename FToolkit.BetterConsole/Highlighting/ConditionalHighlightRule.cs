using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>
/// 一条「条件高亮」规则：满足全部条件时，把命中的词刷成指定颜色。
/// 由 <see cref="HighlightRuleBuilder"/> 生成，再经
/// <see cref="HighlightSchema.AddWhen(AnsiColor, bool, HighlightRule)"/> 注册。
/// </summary>
public sealed class ConditionalHighlightRule
{
    readonly string[] _words;
    readonly Regex[] _patterns;
    readonly Func<HighlightContext, bool>[] _conditions;
    readonly int[]? _indices;

    /// <summary>限定命令；null 表示对所有命令生效（命令名本身始终不参与）。</summary>
    public string? Command { get; }

    /// <summary>限定的参数位置；null 或空表示任意位置。</summary>
    public IReadOnlyList<int>? Indices => _indices;

    /// <summary>白名单词表；空表示不做词表限制。</summary>
    public IReadOnlyList<string> Words => _words;

    /// <summary>正则白名单，需全部匹配。</summary>
    public IReadOnlyList<Regex> Patterns => _patterns;

    /// <summary>上下文判断白名单，需全部返回 true。</summary>
    public IReadOnlyList<Func<HighlightContext, bool>> Conditions => _conditions;

    /// <summary>true 表示没有限定命令，即「全局规则」。</summary>
    public bool IsGlobal => Command is null;

    public AnsiColor Color { get; }
    public bool Bold { get; }

    internal ConditionalHighlightRule(
        string? command,
        int[]? indices,
        string[] words,
        Regex[] patterns,
        Func<HighlightContext, bool>[] conditions,
        AnsiColor color,
        bool bold)
    {
        Command = string.IsNullOrEmpty(command) ? null : command;
        _indices = indices is { Length: > 0 } ? indices : null;
        _words = words ?? Array.Empty<string>();
        _patterns = patterns ?? Array.Empty<Regex>();
        _conditions = conditions ?? Array.Empty<Func<HighlightContext, bool>>();
        Color = color;
        Bold = bold;
    }

    /// <summary>复制一份并换颜色，供 <c>AddWhen(color, bold, rule)</c> 使用。</summary>
    public ConditionalHighlightRule WithStyle(AnsiColor color, bool bold)
        => new(Command, _indices, _words, _patterns, _conditions, color, bold);

    /// <summary>判断当前词是否应该被这条规则染色。</summary>
    public bool Matches(HighlightContext context)
    {
        if (context is null) return false;

        // 命令名本身永远不参与条件高亮：需求要求「命令除外」。
        if (context.IsCommand) return false;

        if (Command is not null && !context.IsCommandOf(Command)) return false;

        if (_indices is not null && Array.IndexOf(_indices, context.Index) < 0) return false;

        if (_words.Length > 0 && !HitWord(context.Word)) return false;

        for (int i = 0; i < _patterns.Length; i++)
            if (!SafeMatch(_patterns[i], context.Word)) return false;

        for (int i = 0; i < _conditions.Length; i++)
            if (!SafeInvoke(_conditions[i], context)) return false;

        return true;
    }

    bool HitWord(string word)
    {
        for (int i = 0; i < _words.Length; i++)
            if (string.Equals(_words[i], word, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    // 正则 / 委托出任何问题都只当作「不命中」，避免打字过程中抛异常打断渲染。
    static bool SafeMatch(Regex regex, string word)
    {
        try { return regex.IsMatch(word); }
        catch { return false; }
    }

    static bool SafeInvoke(Func<HighlightContext, bool> condition, HighlightContext context)
    {
        try { return condition(context); }
        catch { return false; }
    }

    public override string ToString()
    {
        string scope = Command is null ? "(全局)" : Command;
        string words = _words.Length == 0 ? "*" : string.Join("|", _words);
        return $"{scope} {words} -> {Color}{(Bold ? "+bold" : string.Empty)}";
    }
}
