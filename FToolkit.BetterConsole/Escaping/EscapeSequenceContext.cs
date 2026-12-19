using System;

namespace FToolkit.BetterConsole;

/// <summary>
/// 一条转义序列的上下文，交给规则表 / 自定义委托判断该怎么替换。
/// <para>
/// 例：文本 <c>`n</c>（转义符 <c>`</c>、被转义字符 <c>n</c>）构造出来是
/// <c>EscapeCharacter = '`'</c>、<c>Character = 'n'</c>、
/// <c>EscapeSequence = "`n"</c>。
/// </para>
/// </summary>
public sealed class EscapeSequenceContext
{
    /// <summary>实际生效的转义符（字符串内外可能不同）。</summary>
    public char EscapeCharacter { get; }

    /// <summary>紧跟在转义符后面的那个字符（未做任何归一化）。</summary>
    public char Character { get; }

    /// <summary>完整的转义序列文本，含转义符本身。</summary>
    public string EscapeSequence { get; }

    /// <summary>true 表示这条序列出现在引号（字符串）内部。</summary>
    public bool InString { get; }

    public EscapeSequenceContext(char escapeCharacter, char character, bool inString = false)
    {
        EscapeCharacter = escapeCharacter;
        Character = character;
        InString = inString;
        EscapeSequence = string.Concat(escapeCharacter, character);
    }

    /// <summary>原样文本（转义符 + 字符）。也等于 <see cref="EscapeSequence"/>。</summary>
    public string Literal => EscapeSequence;

    /// <summary>只保留被转义的字符（丢掉转义符）。</summary>
    public string WithoutEscapeCharacter => Character.ToString();

    public override string ToString() => EscapeSequence;
}
