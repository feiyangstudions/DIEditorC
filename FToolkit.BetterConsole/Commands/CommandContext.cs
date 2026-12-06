using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Commands;

public sealed class CommandContext<U>
{
    public IReadOnlyList<string> Args { get; }
    public string RawLine { get; }
    public U UserState { get; }
    public CommandRegistry<U> Registry { get; }

    public CommandContext(
        IReadOnlyList<string> args,
        string rawLine,
        U userState,
        CommandRegistry<U> registry)
    {
        Args = args; RawLine = rawLine; UserState = userState; Registry = registry;
    }

    /// <summary>取宿主自己的状态对象。</summary>
    public T? State<T>() where T : class => UserState as T;

    // ================= 输出 =================
    // 约定：Write / Warn / Error 只写内容、不换行；需要换行请用 ...Line 版本。

    /// <summary>写一段文本，<b>不换行</b>，光标停在文本末尾。</summary>
    public void Write(string text, AnsiColor color = AnsiColor.Default, bool bold = false)
        => Console.Out.Write(Ansi.Sgr(color, bold) + text + Ansi.Reset);

    /// <summary>写一段文本并<b>换行</b>；不传参数时只输出一个空行。</summary>
    public void WriteLine(string text = "", AnsiColor color = AnsiColor.Default, bool bold = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            Console.Out.Write(Ansi.NewLine);
            return;
        }

        Console.Out.Write(Ansi.Sgr(color, bold) + text + Ansi.Reset + Ansi.NewLine);
    }

    /// <summary>只输出一个换行，用于配合不换行的 <see cref="Write"/>。</summary>
    public void NewLine() => Console.Out.Write(Ansi.NewLine);

    /// <summary>黄色提示，<b>不换行</b>。</summary>
    public void Warn(string text) => Write(text, AnsiColor.Yellow);

    /// <summary>黄色提示并<b>换行</b>。</summary>
    public void WarnLine(string text = "") => WriteLine(text, AnsiColor.Yellow);

    /// <summary>红色错误，<b>不换行</b>。</summary>
    public void Error(string text) => Write(text, AnsiColor.BrightRed);

    /// <summary>红色错误并<b>换行</b>。</summary>
    public void ErrorLine(string text = "") => WriteLine(text, AnsiColor.BrightRed);

    public void Clear() => ConsoleScreen.Clear();

    // ================= 输入：ReadChar / ReadLine =================
    // 说明：以下全是新增成员，原有字段与方法签名一律未改动。

    /// <summary>
    /// 读一个字符，效果同 <c>Console.ReadLine</c> 之外的 <c>Console.ReadKey()</c> 的字符形态：
    /// 按键按下立即返回，不必等回车。<b>默认回显</b>（与 <c>Console.ReadKey()</c> 一致）。
    /// 返回 '\0' 表示输入已结束（EOF 或 Ctrl+C）。
    /// </summary>
    /// <param name="echo">是否把按下的字符回显到屏幕。默认 true。</param>
    public char ReadChar(bool echo = true) => ReadKey(echo).KeyChar;

    /// <summary>
    /// 读一个按键并保留完整信息（方向键、功能键的 KeyChar 为 '\0'）。
    /// 按下即立即响应，不会等待回车。<b>默认回显</b>，只有可打印字符会被写回屏幕。
    /// </summary>
    /// <param name="echo">是否把按下的字符回显到屏幕。默认 true。</param>
    public ConsoleKeyInfo ReadKey(bool echo = true)
    {
        ConsoleKeyInfo key;

        try
        {
            // 一律用 intercept: true 自己接管回显，避免"终端已回显 + 我们再写一次"的双字问题。
            key = Console.ReadKey(intercept: true);
        }
        catch (InvalidOperationException)
        {
            // 输入被重定向（Console.In 不是终端）时 ReadKey 不可用，退化为读一个字符。
            return ReadFallback(echo);
        }
        catch (IOException)
        {
            return new ConsoleKeyInfo('\0', ConsoleKey.NoName, false, false, false);
        }

        if (echo && key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
        {
            Console.Out.Write(key.KeyChar);
            Console.Out.Flush();
        }

        return key;
    }

    static ConsoleKeyInfo ReadFallback(bool echo)
    {
        int ch = Console.In.Read();
        if (ch < 0) return new ConsoleKeyInfo('\0', ConsoleKey.NoName, false, false, false);

        char c = (char)ch;
        if (echo && !char.IsControl(c)) { Console.Out.Write(c); Console.Out.Flush(); }
        return new ConsoleKeyInfo(c, KeyOf(c), false, false, false);
    }

    /// <summary>
    /// 读一整行，效果同 Console.ReadLine：回显、支持退格/方向键/Home/End，回车结束。
    /// 直接回车（没有输入任何字符）返回 <see cref="string.Empty"/>；
    /// 返回 null 表示输入流已结束（Ctrl+C 或 EOF），供交互主循环判断退出。
    /// </summary>
    public string? ReadLine()
    {
        // 重定向/管道输入直接交给 Console，保持原生行为（也避免 ReadKey 抛异常）。
        if (Console.IsInputRedirected) return Console.ReadLine();

        var buffer = new StringBuilder();
        int cursor = 0;
        int startColumn = CursorColumn();

        while (true)
        {
            ConsoleKeyInfo key;

            try { key = Console.ReadKey(intercept: true); }
            catch (InvalidOperationException) { return Console.ReadLine(); }
            catch (IOException) { return null; }

            if ((key.Modifiers & ConsoleModifiers.Control) != 0 && key.Key == ConsoleKey.C)
            {
                Console.Out.Write(Ansi.NewLine);
                Console.Out.Flush();
                return null;
            }

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.Out.Write(Ansi.NewLine);
                    Console.Out.Flush();
                    // 没有输入任何字符时返回空字符串，而不是 null（null 只表示输入流结束）。
                    return buffer.ToString();

                case ConsoleKey.Backspace:
                    if (cursor > 0)
                    {
                        int prev = TextWidth.PrevIndex(buffer.ToString(), cursor);
                        buffer.Remove(prev, cursor - prev);
                        cursor = prev;
                        Redraw(buffer.ToString(), startColumn, cursor);
                    }
                    break;

                case ConsoleKey.Delete:
                    if (cursor < buffer.Length)
                    {
                        buffer.Remove(cursor, TextWidth.NextIndex(buffer.ToString(), cursor) - cursor);
                        Redraw(buffer.ToString(), startColumn, cursor);
                    }
                    break;

                case ConsoleKey.LeftArrow:
                    if (cursor > 0)
                    {
                        cursor = TextWidth.PrevIndex(buffer.ToString(), cursor);
                        MoveTo(startColumn, buffer.ToString(), cursor);
                    }
                    break;

                case ConsoleKey.RightArrow:
                    if (cursor < buffer.Length)
                    {
                        cursor = TextWidth.NextIndex(buffer.ToString(), cursor);
                        MoveTo(startColumn, buffer.ToString(), cursor);
                    }
                    break;

                case ConsoleKey.Home:
                    cursor = 0;
                    MoveTo(startColumn, buffer.ToString(), cursor);
                    break;

                case ConsoleKey.End:
                    cursor = buffer.Length;
                    MoveTo(startColumn, buffer.ToString(), cursor);
                    break;

                default:
                    if (char.IsControl(key.KeyChar)) break;
                    buffer.Insert(cursor, key.KeyChar);
                    cursor++;
                    Redraw(buffer.ToString(), startColumn, cursor);
                    break;
            }
        }
    }

    /// <summary>同 ReadLine()，但去掉首尾空白；输入结束返回空字符串。</summary>
    public string ReadLineTrimmed() => ReadLine()?.Trim() ?? string.Empty;

    /// <summary>先输出提示再读一行。</summary>
    public string? Prompt(string prompt)
    {
        if (!string.IsNullOrEmpty(prompt))
        {
            Console.Out.Write(prompt);
            Console.Out.Flush();
        }
        return ReadLine();
    }

    static void Redraw(string text, int startColumn, int cursor)
    {
        Console.Out.Write(Ansi.CR + Ansi.EraseToEol);
        Console.Out.Write(Ansi.CursorTo(startColumn + 1));
        Console.Out.Write(text);
        Console.Out.Write(Ansi.CursorTo(startColumn + TextWidth.Of(text, 0, cursor) + 1));
        Console.Out.Flush();
    }

    static void MoveTo(int startColumn, string text, int cursor)
    {
        Console.Out.Write(Ansi.CursorTo(startColumn + TextWidth.Of(text, 0, cursor) + 1));
        Console.Out.Flush();
    }

    static int CursorColumn()
    {
        try { return Math.Max(0, Console.CursorLeft); }
        catch { return 0; }
    }

    static ConsoleKey KeyOf(char c) => c switch
    {
        '\r' or '\n' => ConsoleKey.Enter,
        '\t' => ConsoleKey.Tab,
        ' ' => ConsoleKey.Spacebar,
        >= 'a' and <= 'z' => ConsoleKey.A + (c - 'a'),
        >= 'A' and <= 'Z' => ConsoleKey.A + (c - 'A'),
        >= '0' and <= '9' => ConsoleKey.D0 + (c - '0'),
        _ => ConsoleKey.NoName,
    };
}
