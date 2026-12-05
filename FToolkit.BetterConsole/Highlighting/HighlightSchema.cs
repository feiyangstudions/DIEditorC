using System;
using System.Collections.Generic;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>一条全局映射：词 → 类型 + 颜色。</summary>
public readonly struct HighlightRule
{
    public string Word { get; }
    public TokenKind Kind { get; }
    public AnsiColor Color { get; }
    public bool Bold { get; }

    public HighlightRule(string word, TokenKind kind, AnsiColor color, bool bold = false)
    {
        Word = word ?? throw new ArgumentNullException(nameof(word));
        Kind = kind;
        Color = color;
        Bold = bold;
    }
}

/// <summary>配色方案：全局词表 + 各命令的位置参数表 + 各类型默认色。</summary>
public sealed class HighlightSchema
{
    readonly List<HighlightRule> _rules = new();
    readonly Dictionary<string, HighlightRule> _index = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<TokenKind, AnsiColor> _colors = new();
    readonly HashSet<TokenKind> _bold = new();

    readonly Dictionary<string, ArgumentHighlightSet> _arguments
        = new(StringComparer.OrdinalIgnoreCase);

    readonly Dictionary<string, string> _canonical
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>是否把 -v / --help 这类开关判为灰色参数。</summary>
    public bool HighlightOptions { get; set; } = true;

    /// <summary>参数 / 子命令表是否区分大小写，默认 true。</summary>
    public bool ArgumentsCaseSensitive { get; set; } = true;

    public IReadOnlyList<HighlightRule> Rules => _rules;

    public IEnumerable<ArgumentHighlightSet> ArgumentSets => _arguments.Values;

    // ================= 全局词表 =================

    public HighlightSchema Add(string word, TokenKind kind, AnsiColor color, bool bold = false)
    {
        var rule = new HighlightRule(word, kind, color, bold);
        _rules.Add(rule);
        _index.TryAdd(word, rule);
        return this;
    }

    public HighlightSchema Add(params HighlightRule[] rules)
    {
        foreach (HighlightRule rule in rules)
        {
            _rules.Add(rule);
            _index.TryAdd(rule.Word, rule);
        }
        return this;
    }

    public HighlightSchema SetColor(TokenKind kind, AnsiColor color, bool bold = false)
    {
        _colors[kind] = color;
        if (bold) _bold.Add(kind); else _bold.Remove(kind);
        return this;
    }

    public AnsiColor ColorOf(TokenKind kind)
        => _colors.TryGetValue(kind, out AnsiColor color) ? color : AnsiColor.Default;

    public bool BoldOf(TokenKind kind) => _bold.Contains(kind);

    public bool TryMatch(string word, out HighlightRule rule)
        => _index.TryGetValue(word, out rule);

    // ================= 命令位置参数表 =================

    /// <summary>取（必要时创建）某命令的参数表。命令名大小写不敏感。</summary>
    public ArgumentHighlightSet Arguments(string command)
    {
        string key = ResolveCommand(command);

        if (!_arguments.TryGetValue(key, out ArgumentHighlightSet? set))
        {
            set = new ArgumentHighlightSet(key, ArgumentsCaseSensitive);
            _arguments[key] = set;
        }
        return set;
    }

    /// <summary>任意位置都生效的参数名。</summary>
    public HighlightSchema AddArgument(string command, string name, AnsiColor color, bool bold = false)
    {
        Arguments(command).Add(name, color, bold);
        return this;
    }

    public HighlightSchema AddArguments(string command, AnsiColor color, bool bold, params string[] names)
    {
        Arguments(command).Add(color, bold, names);
        return this;
    }

    /// <summary>只在第 index 个位置参数上生效（0 起）。</summary>
    public HighlightSchema AddArgumentAt(string command, int index, string name,
                                         AnsiColor color, bool bold = false)
    {
        Arguments(command).At(index, name, color, bold);
        return this;
    }

    public HighlightSchema AddArgumentsAt(string command, int index,
                                          AnsiColor color, bool bold, params string[] names)
    {
        Arguments(command).At(index, color, bold, names);
        return this;
    }

    /// <summary>任意位置上未命中规则时的兜底色。</summary>
    public HighlightSchema SetArgumentFallback(string command, AnsiColor color, bool bold = false)
    {
        Arguments(command).WithFallback(color, bold);
        return this;
    }

    /// <summary>只对第 index 个位置设定兜底色。</summary>
    public HighlightSchema SetArgumentFallbackAt(string command, int index,
                                                 AnsiColor color, bool bold = false)
    {
        Arguments(command).WithFallbackAt(index, color, bold);
        return this;
    }

    public bool TryGetArguments(string command, out ArgumentHighlightSet set)
        => _arguments.TryGetValue(ResolveCommand(command), out set!);

    /// <summary>按「命令 + 词 + 位置」查参数表。</summary>
    public bool TryMatchArgument(string command, string word, int position, out HighlightRule rule)
    {
        if (TryGetArguments(command, out ArgumentHighlightSet set)
            && set.TryMatch(word, position, out rule))
            return true;

        rule = default;
        return false;
    }

    // ================= 别名归一化 =================

    /// <summary>
    /// 登记别名 → 主名。之后 Arguments("select") 会自动指向 sel 的参数表，
    /// 别名自己的那份表会整张合并进来，不会出现两套配置。
    /// </summary>
    public HighlightSchema Alias(string alias, string canonical)
    {
        if (string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(canonical)) return this;
        if (string.Equals(alias, canonical, StringComparison.OrdinalIgnoreCase)) return this;

        _canonical[alias] = canonical;

        if (_arguments.TryGetValue(alias, out ArgumentHighlightSet? aliasSet))
        {
            ArgumentHighlightSet target = Arguments(canonical);   // 先建好主名那张表
            target.Absorb(aliasSet);
            _arguments.Remove(alias);
        }
        return this;
    }

    public string ResolveCommand(string word)
        => _canonical.TryGetValue(word, out string? canonical) ? canonical : word;

    // ================= 默认方案 =================

    /// <summary>只给各 TokenKind 定基础色，不含任何具体业务词。</summary>
    public static HighlightSchema CreateDefault() => new HighlightSchema()
        .SetColor(TokenKind.Command, AnsiColor.BrightWhite, true)
        .SetColor(TokenKind.Parameter, AnsiColor.BrightBlack)
        .SetColor(TokenKind.String, AnsiColor.Green)
        .SetColor(TokenKind.Number, AnsiColor.BrightMagenta)
        .SetColor(TokenKind.Variable, AnsiColor.Cyan)
        .SetColor(TokenKind.Operator, AnsiColor.Magenta)
        .SetColor(TokenKind.Redirect, AnsiColor.Magenta)
        .SetColor(TokenKind.Comment, AnsiColor.BrightBlack)
        .SetColor(TokenKind.Error, AnsiColor.BrightRed);
}
