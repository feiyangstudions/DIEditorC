using System;
using System.Collections.Generic;

namespace FToolkit.BetterConsole;

/// <summary>转义序列未命中规则表时的处理策略。</summary>
public enum EscapeUnmatchedBehavior
{
    /// <summary>原样保留（<c>`x</c> 仍是 <c>`x</c>）。默认。</summary>
    Keep = 0,

    /// <summary>删掉转义符，只留后面的字符（<c>`x</c> 变成 <c>x</c>）。</summary>
    DropEscapeCharacter = 1,

    /// <summary>交给 <see cref="EscapeSequenceRules.Default(Func{EscapeSequenceContext, string?})"/> 注册的委托决定。</summary>
    Custom = 2,
}

/// <summary>
/// 转义序列规则表：一个「转义符后面的字符」对应一段替换文本。
/// <para>
/// 所有方法都返回自身，可以链式写：
/// <code>
/// var rules = EscapeSequenceRules.CreateDefault()
///     .Add('`', "`")      // `` 转义为 `
///     .Add('n', "\n")     // `n 转义为换行
///     .DropUnmatched();   // 没配的序列只丢转义符
/// </code>
/// </para>
/// <para>
/// 查表规则：先看 <see cref="TryGet"/> 是否命中；没命中再按
/// <see cref="Unmatched"/> 处理（原样 / 丢转义符 / 自定义委托）。
/// </para>
/// </summary>
public sealed class EscapeSequenceRules
{
    readonly Dictionary<char, string> _map = new();

    /// <summary>未命中规则表时的策略，默认 <see cref="EscapeUnmatchedBehavior.Keep"/>。</summary>
    public EscapeUnmatchedBehavior Unmatched { get; private set; } = EscapeUnmatchedBehavior.Keep;

    /// <summary><see cref="Unmatched"/> 为 <see cref="EscapeUnmatchedBehavior.Custom"/> 时调用的委托。</summary>
    public Func<EscapeSequenceContext, string?>? CustomResolver { get; private set; }

    /// <summary>已登记的规则条数。</summary>
    public int Count => _map.Count;

    public EscapeSequenceRules() { }

    /// <summary>建一张空表（什么都不转义，未命中原样保留）。</summary>
    public static EscapeSequenceRules CreateEmpty() => new();

    /// <summary>
    /// 建一张常用转义表：<c>\\</c> <c>\"</c> <c>\'</c> <c>\n</c> <c>\r</c> <c>\t</c>
    /// <c>\0</c> <c>\a</c> <c>\b</c> <c>\f</c> <c>\v</c> <c>\e</c>。
    /// <para>表里只登记「转义符后面的字符」，转义符本身由 <see cref="EscapingSettings"/> 决定，所以这张表对 <c>\</c> 和 <c>`</c> 都适用。</para>
    /// </summary>
    public static EscapeSequenceRules CreateDefault()
    {
        return new EscapeSequenceRules()
            .Add('\\', "\\")
            .Add('"', "\"")
            .Add('\'', "'")
            .Add('n', "\n")
            .Add('r', "\r")
            .Add('t', "\t")
            .Add('0', "\0")
            .Add('a', "\a")
            .Add('b', "\b")
            .Add('f', "\f")
            .Add('v', "\v")
            .Add('e', "\u001b");
    }

    /// <summary>登记一条规则：转义符 + <paramref name="character"/> 替换为 <paramref name="value"/>。</summary>
    /// <param name="character">转义符后面的字符。</param>
    /// <param name="value">替换后的文本，可以是空串（表示整条序列被删掉）。</param>
    public EscapeSequenceRules Add(char character, string value)
    {
        _map[character] = value ?? string.Empty;
        return this;
    }

    /// <summary>删掉一条规则。</summary>
    public EscapeSequenceRules Remove(char character)
    {
        _map.Remove(character);
        return this;
    }

    /// <summary>清空全部规则。</summary>
    public EscapeSequenceRules Clear()
    {
        _map.Clear();
        return this;
    }

    /// <summary>查询规则表（不涉及未命中策略）。</summary>
    public bool TryGet(char character, out string value) => _map.TryGetValue(character, out value!);

    /// <summary>未命中时原样保留（默认策略）。</summary>
    public EscapeSequenceRules KeepUnmatched()
    {
        Unmatched = EscapeUnmatchedBehavior.Keep;
        CustomResolver = null;
        return this;
    }

    /// <summary>未命中时删掉转义符、只保留后面的字符。</summary>
    public EscapeSequenceRules DropUnmatched()
    {
        Unmatched = EscapeUnmatchedBehavior.DropEscapeCharacter;
        CustomResolver = null;
        return this;
    }

    /// <summary>
    /// 未命中时交给自定义委托处理。委托返回 null 表示「原样保留」。
    /// <code>
    /// .Default(ctx =&gt; ctx.EscapeSequence)   // 原封不动返回
    /// </code>
    /// </summary>
    public EscapeSequenceRules Default(Func<EscapeSequenceContext, string?> resolver)
    {
        CustomResolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        Unmatched = EscapeUnmatchedBehavior.Custom;
        return this;
    }

    /// <summary>直接指定未命中策略。</summary>
    public EscapeSequenceRules Default(EscapeUnmatchedBehavior behavior)
    {
        Unmatched = behavior;
        if (behavior != EscapeUnmatchedBehavior.Custom) CustomResolver = null;
        return this;
    }

    /// <summary>解析一条转义序列，返回应写入结果的文本。</summary>
    public string Resolve(EscapeSequenceContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));

        if (_map.TryGetValue(context.Character, out string? mapped)) return mapped;

        return Unmatched switch
        {
            EscapeUnmatchedBehavior.DropEscapeCharacter => context.WithoutEscapeCharacter,
            EscapeUnmatchedBehavior.Custom => CustomResolver?.Invoke(context) ?? context.Literal,
            _ => context.Literal,
        };
    }
}
