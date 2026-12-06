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

    /// <summary>
    /// 条件高亮的附加信息；普通词表规则为 null。
    /// 由 HighlightRuleBuilder.Build() 带出，交给 AddWhen 使用。
    /// </summary>
    public ConditionalHighlightRule? Conditional { get; }

    public HighlightRule(string word, TokenKind kind, AnsiColor color, bool bold = false)
        : this(word, kind, color, bold, null) { }

    /// <summary>新增重载（原构造函数保持不变）：带上条件信息。</summary>
    public HighlightRule(string word, TokenKind kind, AnsiColor color, bool bold,
                         ConditionalHighlightRule? conditional)
    {
        Word = word ?? throw new ArgumentNullException(nameof(word));
        Kind = kind;
        Color = color;
        Bold = bold;
        Conditional = conditional;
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

    /// <summary>条件高亮规则（AddWhen 注册），按注册顺序判定。</summary>
    readonly List<ConditionalHighlightRule> _conditional = new();

    /// <summary>是否把 -v / --help 这类开关判为灰色参数。</summary>
    public bool HighlightOptions { get; set; } = true;

    /// <summary>参数 / 子命令表是否区分大小写，默认 true。</summary>
    public bool ArgumentsCaseSensitive { get; set; } = true;

    public IReadOnlyList<HighlightRule> Rules => _rules;

    public IEnumerable<ArgumentHighlightSet> ArgumentSets => _arguments.Values;

    /// <summary>已注册的条件高亮规则。</summary>
    public IReadOnlyList<ConditionalHighlightRule> ConditionalRules => _conditional;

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

    // ================= 条件高亮（AddWhen） =================

    /// <summary>
    /// 注册一条条件高亮规则：满足 rule 里的全部条件时，把命中的词刷成 color/bold。
    /// <para>
    /// 典型用法：
    /// <code>
    /// schema.AddWhen(AnsiColor.BrightBlue, false,
    ///     new HighlightRuleBuilder()
    ///         .ApplyTo("set")
    ///         .ArgumentIndex(1)
    ///         .If(ctx =&gt; ctx.PreviousArgument == "filename")
    ///         .Highlight("add", "remove", "ren")
    ///         .Build());
    /// </code>
    /// </para>
    /// <para>不调用 ApplyTo 即为全局规则：对所有命令生效，但命令名本身永不着色。</para>
    /// </summary>
    public HighlightSchema AddWhen(AnsiColor color, bool bold, HighlightRule rule)
    {
        ConditionalHighlightRule conditional = rule.Conditional
            ?? BuildFromPlainRule(rule);      // 兼容直接传普通词表规则的情况

        _conditional.Add(conditional.WithStyle(color, bold));
        return this;
    }

    /// <summary>注册条件高亮，颜色取 rule.Color / rule.Bold。</summary>
    public HighlightSchema AddWhen(HighlightRule rule)
        => AddWhen(rule.Color, rule.Bold, rule);

    /// <summary>直接注册一个已构造好的条件规则（颜色以规则自身为准）。</summary>
    public HighlightSchema AddWhen(ConditionalHighlightRule rule)
    {
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        _conditional.Add(rule);
        return this;
    }

    /// <summary>注册条件高亮：由一个 Builder 现配现用。</summary>
    public HighlightSchema AddWhen(AnsiColor color, bool bold, HighlightRuleBuilder builder)
    {
        if (builder is null) throw new ArgumentNullException(nameof(builder));
        return AddWhen(builder.BuildConditional(color, bold));
    }

    static ConditionalHighlightRule BuildFromPlainRule(HighlightRule rule)
    {
        string[] words = string.IsNullOrEmpty(rule.Word)
            ? Array.Empty<string>()
            : rule.Word.Split('|', StringSplitOptions.RemoveEmptyEntries);

        return new ConditionalHighlightRule(null, null, words,
            Array.Empty<System.Text.RegularExpressions.Regex>(),
            Array.Empty<Func<HighlightContext, bool>>(),
            rule.Color, rule.Bold);
    }

    /// <summary>清空全部条件高亮规则，便于热重载配置。</summary>
    public HighlightSchema ClearConditionalRules()
    {
        _conditional.Clear();
        return this;
    }

    /// <summary>
    /// 按上下文判定条件高亮。命令专属规则优先于全局规则，同类按注册顺序取第一条命中。
    /// </summary>
    public bool TryMatchConditional(HighlightContext context, out AnsiColor color, out bool bold)
    {
        if (context is not null && _conditional.Count > 0)
        {
            foreach (ConditionalHighlightRule rule in _conditional)
            {
                if (rule.IsGlobal) continue;
                if (rule.Matches(context)) { color = rule.Color; bold = rule.Bold; return true; }
            }

            foreach (ConditionalHighlightRule rule in _conditional)
            {
                if (!rule.IsGlobal) continue;
                if (rule.Matches(context)) { color = rule.Color; bold = rule.Bold; return true; }
            }
        }

        color = AnsiColor.Default;
        bold = false;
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
