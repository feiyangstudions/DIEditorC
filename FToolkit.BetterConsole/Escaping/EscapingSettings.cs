using System;

namespace FToolkit.BetterConsole;

/// <summary>
/// 命令行转义设置。<b>不设置（<see cref="BetterConsoleOptions{S}.EscapingSettings"/> 为 null）时不做任何转义</b>，
/// 引号内外都按原始字符原样处理。
/// <para>
/// 字符串外与字符串内可以分别开关、分别用不同的转义符：
/// </para>
/// <code>
/// EscapingSettings = new EscapingSettings
/// {
///     EscapeCharacter = '\0',
///     Enabled = false,              // 字符串外不处理转义
///     EscapeCharacterInString = '`',
///     EnabledInString = true,       // 字符串内用 ` 作转义符
///     Rules = EscapeSequenceRules.CreateDefault(),
/// }
/// </code>
/// <para>
/// 匹配规则见 <see cref="Rules"/>；未命中时的行为由
/// <see cref="EscapeSequenceRules.Unmatched"/> 决定（原样 / 删转义符 / 自定义）。
/// </para>
/// </summary>
public sealed class EscapingSettings
{
    /// <summary>
    /// 字符串<b>外</b>的转义符，默认 <c>\</c>。设为 <c>'\0'</c> 表示字符串外没有转义符。
    /// </summary>
    public char EscapeCharacter { get; set; } = '\\';

    /// <summary>是否处理字符串<b>外</b>的转义。默认 true（但整体仍受 <see cref="BetterConsoleOptions{S}.EscapingSettings"/> 是否为 null 控制）。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 字符串<b>内</b>的转义符，默认 <c>\</c>。设为 <c>'\0'</c> 表示字符串内没有转义符。
    /// </summary>
    public char EscapeCharacterInString { get; set; } = '\\';

    /// <summary>是否处理字符串<b>内</b>的转义。默认 true。</summary>
    public bool EnabledInString { get; set; } = true;

    /// <summary>转义匹配规则表；未赋值时用 <see cref="EscapeSequenceRules.CreateDefault"/>。</summary>
    public EscapeSequenceRules Rules { get; set; } = EscapeSequenceRules.CreateDefault();

    /// <summary>字符串外当前是否真的会处理转义。</summary>
    public bool IsOutsideActive => Enabled && EscapeCharacter != '\0';

    /// <summary>字符串内当前是否真的会处理转义。</summary>
    public bool IsInStringActive => EnabledInString && EscapeCharacterInString != '\0';

    /// <summary>取字符串外应使用的转义符；不处理转义时返回 <c>'\0'</c>。</summary>
    public char OutsideEscapeChar => IsOutsideActive ? EscapeCharacter : '\0';

    /// <summary>取字符串内应使用的转义符；不处理转义时返回 <c>'\0'</c>。</summary>
    public char InStringEscapeChar => IsInStringActive ? EscapeCharacterInString : '\0';

    /// <summary>完全关闭转义（引号内外都不处理）。</summary>
    public static EscapingSettings None => new()
    {
        Enabled = false,
        EnabledInString = false,
        EscapeCharacter = '\0',
        EscapeCharacterInString = '\0',
        Rules = EscapeSequenceRules.CreateEmpty(),
    };

    /// <summary>
    /// 旧版（1.0）行为：<b>只有双引号内</b>处理 <c>\n</c> <c>\t</c> <c>\r</c> <c>\"</c> <c>\\</c>，
    /// 未命中原样保留转义符。需要兼容旧输入时把它赋给
    /// <see cref="BetterConsoleOptions{S}.EscapingSettings"/> 即可。
    /// </summary>
    public static EscapingSettings Legacy => new()
    {
        Enabled = false,
        EnabledInString = true,
        EscapeCharacter = '\0',
        EscapeCharacterInString = '\\',
        Rules = EscapeSequenceRules.CreateEmpty()
            .Add('n', "\n")
            .Add('t', "\t")
            .Add('r', "\r")
            .Add('"', "\"")
            .Add('\\', "\\"),
    };

    /// <summary>常用配置的简写：只在引号内用 <paramref name="escapeChar"/> 做转义。</summary>
    public static EscapingSettings InStringOnly(char escapeChar = '\\',
                                               EscapeSequenceRules? rules = null) => new()
    {
        Enabled = false,
        EscapeCharacter = '\0',
        EnabledInString = true,
        EscapeCharacterInString = escapeChar,
        Rules = rules ?? EscapeSequenceRules.CreateDefault(),
    };
}
