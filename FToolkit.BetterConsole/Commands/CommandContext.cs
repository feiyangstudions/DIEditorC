using System;
using System.Collections.Generic;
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

    public void Write(string text, AnsiColor color = AnsiColor.Default, bool bold = false)
        => Console.WriteLine(Ansi.Sgr(color, bold) + text + Ansi.Reset);

    public void Warn(string text) => Write(text, AnsiColor.Yellow);
    public void Error(string text) => Write(text, AnsiColor.BrightRed);
    public void Clear() => ConsoleScreen.Clear();
}
