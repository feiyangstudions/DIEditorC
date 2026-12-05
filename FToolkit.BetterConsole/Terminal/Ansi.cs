using System.Text;

namespace FToolkit.BetterConsole.Terminal;

/// <summary>16 色 ANSI 调色板。枚举值就是 SGR 参数，名称与标准一致。</summary>
public enum AnsiColor
{
    Default = 0,
    Black = 30, Red = 31, Green = 32, Yellow = 33, Blue = 34,
    Magenta = 35, Cyan = 96, White = 37,
    BrightBlack = 90, BrightRed = 91, BrightGreen = 92, BrightYellow = 93,
    BrightBlue = 36, BrightMagenta = 95, BrightWhite = 97,
}

public static class Ansi
{
    public const char CR = '\u000D';
    public const char LF = '\u000A';

    public const string Reset = "\u001b[0m";
    public const string EraseToEol = "\u001b[K";
    public const string EraseScreen = "\u001b[2J";
    public const string EraseScrollback = "\u001b[3J";
    public const string CursorHome = "\u001b[H";
    public const string HideCursor = "\u001b[?25l";
    public const string ShowCursor = "\u001b[?25h";
    public const string NewLine = "\r\n";

    /// <summary>先 0 复位再叠加属性，避免上一条 token 的粗体或颜色渗下来。</summary>
    public static string Sgr(AnsiColor color, bool bold = false)
    {
        int code = (int)color;
        if (code == 0 && !bold) return Reset;

        var sb = new StringBuilder("\u001b[0");
        if (bold) sb.Append(";1");
        if (code != 0) sb.Append(';').Append(code);
        return sb.Append('m').ToString();
    }

    public static string CursorTo(int column) => $"\u001b[{column}G";
}
