using System;
using System.Collections.Generic;
using System.Linq;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Terminal;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole.Commands;

public sealed class CommandRegistry<S>
{
    readonly List<CommandInfo<S>> _commands = new();
    readonly Dictionary<string, CommandInfo<S>> _index = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<CommandInfo<S>> Commands => _commands;

    /// <summary>
    /// 注册表关联的全局选项（新增）。由 <c>BetterConsoleShell&lt;S&gt;</c> 在启动时挂上，
    /// 命令里通过 <c>CommandContext.Options</c> 读写的就是它。
    /// <para>宿主自己驱动注册表时可以手动赋值；为 null 时上下文会给一份独立的默认选项。</para>
    /// </summary>
    public BetterConsoleOptions<S>? Options { get; set; }

    /// <summary>
    /// 注册表默认使用的脚本解析器（新增）。<c>ctx.Run()</c> / <c>ctx.RunFile()</c> 用它切分语句，
    /// 由 shell 在启动时同步为 <c>BetterConsoleShell.Parser</c>。
    /// </summary>
    public IScriptParser Parser { get; set; } = DefaultScriptParser.Instance;

    /// <summary>
    /// 把命令名和全部别名同步进配色方案：别名继承主人命令的颜色。
    /// 方案里已有同名规则时不覆盖，所以想给某个别名单独上色，
    /// 在宿主 schema 里先声明它即可。可重复调用，不会产生重复规则。
    /// </summary>
    public void ApplyTo(HighlightSchema schema,
                    AnsiColor fallbackColor = AnsiColor.Blue,
                    bool fallbackBold = true)
    {
        if (schema is null) throw new ArgumentNullException(nameof(schema));

        foreach (CommandInfo<S> command in _commands)
        {
            if (!schema.TryMatch(command.Name, out HighlightRule rule))
                rule = new HighlightRule(command.Name, TokenKind.Command, fallbackColor, fallbackBold);

            AddIfAbsent(schema, rule.Word, rule.Kind, rule.Color, rule.Bold);

            foreach (string alias in command.Aliases)
            {
                AddIfAbsent(schema, alias, rule.Kind, rule.Color, rule.Bold);
                schema.Alias(alias, command.Name);      // 让别名继承主人命令的参数表
            }
        }
    }

    static void AddIfAbsent(HighlightSchema schema, string word, TokenKind kind, AnsiColor color, bool bold)
    {
        if (!schema.TryMatch(word, out _))
            schema.Add(word, kind, color, bold);
    }

    public void Register(CommandInfo<S> command)
    {
        foreach (string name in command.AllNames())
        {
            if (_index.ContainsKey(name))
                throw new InvalidOperationException($"命令名重复：{name}");
            _index[name] = command;
        }
        _commands.Add(command);
    }

    public bool TryGet(string name, out CommandInfo<S> command)
        => _index.TryGetValue(name, out command!);

    /// <summary>返回 false 表示应退出主循环。</summary>
    public bool Execute(IReadOnlyList<string> args, string rawLine, S userState)
    {
        if (args.Count == 0) return true;

        if (!TryGet(args[0], out CommandInfo<S> command))
        {
            string hint = Suggest(args[0]).FirstOrDefault() ?? "help";
            Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed, true) + "未知命令: " + args[0] + Ansi.Reset
                + Ansi.Sgr(AnsiColor.BrightBlack) + $"  你是不是想输入 {hint}？" + Ansi.Reset);
            return true;
        }

        var rest = args.Skip(1).ToList();
        return command.Invoke(new CommandContext<S>(rest, rawLine, userState, this, Options));
    }

    public IEnumerable<string> Suggest(string prefix)
    {
        if (string.IsNullOrEmpty(prefix)) yield break;

        foreach (CommandInfo<S> command in _commands)
            foreach (string name in command.AllNames())
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    yield return name;
    }

    /// <summary>启动自检：命令名与别名都应在高亮表里有规则。</summary>
    public void WarnMissingRules(HighlightSchema schema)
    {
        foreach (CommandInfo<S> command in _commands)
        {
            if (!schema.TryMatch(command.Name, out _))
                Console.Error.WriteLine($"[高亮表] 缺命令 {command.Name} 的规则。");

            foreach (string alias in command.Aliases)
                if (!schema.TryMatch(alias, out _))
                    Console.Error.WriteLine($"[高亮表] 缺别名 {alias}（属于 {command.Name}）的规则。");
        }
    }
}
