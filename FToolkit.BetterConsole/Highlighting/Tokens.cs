using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

public enum TokenKind
{
    Plain, Command, Parameter, String, Number, Variable, Operator, Redirect, Comment, Error,

    /// <summary>
    /// 由条件高亮规则（<see cref="HighlightSchema.AddWhen(AnsiColor, bool, HighlightRule)"/>）命中的词。
    /// 新成员追加在末尾，原有取值不变。
    /// </summary>
    Highlight,
}

public readonly struct Token
{
    public TokenKind Kind { get; }
    public int Start { get; }
    public int Length { get; }
    public AnsiColor Color { get; }
    public bool Bold { get; }
    public int End => Start + Length;

    public Token(TokenKind kind, int start, int length, AnsiColor color, bool bold = false)
    {
        Kind = kind; Start = start; Length = length; Color = color; Bold = bold;
    }
}
