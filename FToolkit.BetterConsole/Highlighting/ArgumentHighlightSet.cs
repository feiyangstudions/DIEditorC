using System;
using System.Collections.Generic;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>带位置信息的规则，Position 为 -1 表示任意位置。</summary>
public readonly struct PositionalRule
{
    public int Position { get; }
    public HighlightRule Rule { get; }

    public PositionalRule(int position, HighlightRule rule)
    {
        Position = position; Rule = rule;
    }
}

/// <summary>某条命令专属的参数 / 子命令配色表，按位置分桶。</summary>
public sealed class ArgumentHighlightSet
{
    sealed class Slot
    {
        public readonly Dictionary<string, HighlightRule> Index;
        public AnsiColor FallbackColor = AnsiColor.Default;
        public bool FallbackBold;
        public bool HasFallback;

        public Slot(StringComparer comparer) => Index = new Dictionary<string, HighlightRule>(comparer);
    }

    readonly StringComparer _comparer;
    readonly Slot _any;
    readonly Dictionary<int, Slot> _positions = new();
    readonly List<PositionalRule> _rules = new();

    public string Command { get; }

    /// <summary>参数名是否区分大小写。默认 true，与命令行惯例一致。</summary>
    public bool CaseSensitive { get; }

    /// <summary>
    /// 参数表未命中时，是否继续让全局规则表参与判定。默认 false，
    /// 这样 sel 的子命令名不会被全局词表染色。
    /// </summary>
    public bool AllowGlobalRules { get; set; }

    public IReadOnlyList<PositionalRule> Rules => _rules;

    internal ArgumentHighlightSet(string command, bool caseSensitive)
    {
        Command = command;
        CaseSensitive = caseSensitive;
        _comparer = caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        _any = new Slot(_comparer);
    }

    Slot SlotOf(int position)
    {
        if (position < 0) return _any;
        if (!_positions.TryGetValue(position, out Slot? slot))
        {
            slot = new Slot(_comparer);
            _positions[position] = slot;
        }
        return slot;
    }

    // ---------------- 增添规则 ----------------

    /// <summary>任意位置都生效。</summary>
    public ArgumentHighlightSet Add(string name, AnsiColor color, bool bold = false,
                                    TokenKind kind = TokenKind.Command)
    {
        var rule = new HighlightRule(name, kind, color, bold);
        _any.Index.TryAdd(name, rule);
        _rules.Add(new PositionalRule(-1, rule));
        return this;
    }

    public ArgumentHighlightSet Add(AnsiColor color, bool bold, params string[] names)
    {
        foreach (string name in names) Add(name, color, bold);
        return this;
    }

    /// <summary>只在第 index 个位置参数上生效（0 起）。</summary>
    public ArgumentHighlightSet At(int index, string name, AnsiColor color, bool bold = false,
                                  TokenKind kind = TokenKind.Command)
    {
        var rule = new HighlightRule(name, kind, color, bold);
        SlotOf(index).Index.TryAdd(name, rule);
        _rules.Add(new PositionalRule(index, rule));
        return this;
    }

    public ArgumentHighlightSet At(int index, AnsiColor color, bool bold, params string[] names)
    {
        foreach (string name in names) At(index, name, color, bold);
        return this;
    }

    /// <summary>任意位置上，未命中规则时的颜色。</summary>
    public ArgumentHighlightSet WithFallback(AnsiColor color, bool bold = false)
    {
        _any.FallbackColor = color;
        _any.FallbackBold = bold;
        _any.HasFallback = true;
        return this;
    }

    /// <summary>只对第 index 个位置设定兜底色。</summary>
    public ArgumentHighlightSet WithFallbackAt(int index, AnsiColor color, bool bold = false)
    {
        Slot slot = SlotOf(index);
        slot.FallbackColor = color;
        slot.FallbackBold = bold;
        slot.HasFallback = true;
        return this;
    }

    // ---------------- 查询 ----------------

    public bool TryMatch(string word, int position, out HighlightRule rule)
    {
        if (_positions.TryGetValue(position, out Slot? slot) && slot.Index.TryGetValue(word, out rule))
            return true;

        if (_any.Index.TryGetValue(word, out rule))
            return true;

        rule = default;
        return false;
    }

    public bool TryGetFallback(int position, out AnsiColor color, out bool bold)
    {
        if (_positions.TryGetValue(position, out Slot? slot) && slot.HasFallback)
        {
            color = slot.FallbackColor;
            bold = slot.FallbackBold;
            return true;
        }

        if (_any.HasFallback)
        {
            color = _any.FallbackColor;
            bold = _any.FallbackBold;
            return true;
        }

        color = AnsiColor.Default;
        bold = false;
        return false;
    }

    /// <summary>合并另一份参数表（别名归一化时用）。</summary>
    internal void Absorb(ArgumentHighlightSet other)
    {
        foreach (var pair in other._any.Index) _any.Index.TryAdd(pair.Key, pair.Value);
        if (other._any.HasFallback && !_any.HasFallback)
        {
            _any.FallbackColor = other._any.FallbackColor;
            _any.FallbackBold = other._any.FallbackBold;
            _any.HasFallback = true;
        }

        foreach (var pair in other._positions)
        {
            Slot target = SlotOf(pair.Key);
            foreach (var rule in pair.Value.Index) target.Index.TryAdd(rule.Key, rule.Value);
            if (pair.Value.HasFallback && !target.HasFallback)
            {
                target.FallbackColor = pair.Value.FallbackColor;
                target.FallbackBold = pair.Value.FallbackBold;
                target.HasFallback = true;
            }
        }

        _rules.AddRange(other._rules);
        AllowGlobalRules |= other.AllowGlobalRules;
    }
}
