using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

public enum TokenKind
{
    Plain, Command, Parameter, String, Number, Variable, Operator, Redirect, Comment, Error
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
