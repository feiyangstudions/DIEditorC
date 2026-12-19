using System;
using System.Collections.Generic;
using FToolkit.BetterConsole.Scripting;

namespace FToolkit.BetterConsole.Commands;

public sealed class CommandInfo<S>
{
    readonly List<string> _aliases;
    readonly Func<CommandContext<S>, bool> _handler;

    public string Name { get; }
    public string Usage { get; }
    public string Description { get; }
    public IReadOnlyList<string> Aliases => _aliases;

    public CommandInfo(
        string name,
        string usage,
        string description,
        Func<CommandContext<S>, bool> handler,
        params string[] aliases)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("命令名不能为空", nameof(name));

        Name = name;
        Usage = usage;
        Description = description;
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _aliases = new List<string>(aliases ?? Array.Empty<string>());
    }

    /// <summary>
    /// 执行命令，并在命令输出后补一个用于分隔的空行（与手动输入的观感一致）。
    /// <para>
    /// 脚本把回显关掉（<c>RunShowPrompt = false</c>）时不再补这个空行，
    /// 否则输出里会夹着来路不明的空行。
    /// </para>
    /// </summary>
    public bool Invoke(CommandContext<S> context)
    {
        var r = _handler(context);
        if (!ScriptScope.SuppressTrailingBlankLine) Console.WriteLine();
        return r;
    }

    public IEnumerable<string> AllNames()
    {
        yield return Name;
        foreach (string alias in _aliases) yield return alias;
    }
}
