using System;
using System.Collections.Generic;
using System.IO;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Terminal;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole.Scripting;

/// <summary>
/// 可选的内置脚本命令：<c>run</c>（别名 script / source / .）、<c>echo</c>、<c>rem</c>。
/// <para>
/// <b>默认不会注册</b>：只有 <see cref="BetterConsoleOptions{S}.EnableScriptCommands"/> 为 true 时
/// <see cref="BetterConsoleShell{S}.Run()"/> 才会注册它们；脚本本身请直接用
/// <see cref="BetterConsoleShell{S}.Run(string)"/> 执行，不依赖这些命令。
/// </para>
/// </summary>
public static class ScriptCommands
{
    /// <summary>run 命令的全部名字，宿主可据此判断是否已注册。</summary>
    public static readonly string[] RunNames = { "run", "script", "source", "." };

    /// <summary>创建全部内置脚本命令。</summary>
    public static IEnumerable<CommandInfo<S>> Create<S>(CommandRegistry<S> registry,
                                                        BetterConsoleOptions<S> options)
        => Create(registry, options, DefaultScriptParser.Instance);

    /// <summary>用指定解析器创建全部内置脚本命令。</summary>
    public static IEnumerable<CommandInfo<S>> Create<S>(CommandRegistry<S> registry,
                                                        BetterConsoleOptions<S> options,
                                                        IScriptParser? parser)
    {
        var runner = new ScriptRunner<S>(registry, parser ?? DefaultScriptParser.Instance);

        yield return new CommandInfo<S>(
            "run",
            "run <脚本文件|命令文本> [-s]",
            "执行脚本：按分号或换行逐条执行命令。给 -s 时把参数当作脚本文本而不是文件路径。",
            ctx => RunHandler(ctx, runner, options),
            "script", "source", ".");

        yield return new CommandInfo<S>(
            "echo",
            "echo <文本...>",
            "原样输出一段文本。",
            ctx =>
            {
                Console.Out.WriteLine(string.Join(' ', ctx.Args));
                return true;
            });

        yield return new CommandInfo<S>(
            "rem",
            "rem <注释...>",
            "脚本注释，不执行任何操作。",
            _ => true);
    }

    static bool RunHandler<S>(CommandContext<S> ctx, ScriptRunner<S> runner,
                              BetterConsoleOptions<S> options)
    {
        var parts = new List<string>(ctx.Args);
        bool inline = false;

        // 去掉 -s / --script 开关：显式声明后面是脚本文本而不是文件
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            if (parts[i] is "-s" or "--script" or "--inline")
            {
                inline = true;
                parts.RemoveAt(i);
            }
        }

        if (parts.Count == 0)
        {
            ctx.WarnLine("用法：run <脚本文件|命令文本> [-s]");
            return true;
        }

        // 与手动执行脚本共用同一份选项（含 RunShowPrompt / RunEchoOutput / 转义设置）
        // 高亮器与交互输入保持一致：没显式指定时按当前配色方案新建一个
        ScriptRunOptions runOptions = options.CreateScriptRunOptions(
            runner.Parser, ctx.UserState,
            options.Highlighter ?? new RuleBasedHighlighter(options.Schema));

        ScriptResult result;

        if (!inline && parts.Count == 1 && LooksLikeFile(parts[0]))
        {
            result = runner.RunFile(parts[0], ctx.UserState, runOptions);
        }
        else
        {
            // 多参数或用 -s 时，整体当作脚本文本；必要时补回空格
            string script = string.Join(' ', parts);
            result = runner.RunScript(script, ctx.UserState, runOptions);
        }

        // 不再打印「脚本结束：…」这类汇总行（cmd 风格）；只有出错时才提示一句
        if (result.Message is not null)
            ctx.ErrorLine(result.Message);

        // 脚本里若请求退出，把退出意图传回主循环；有失败时同样视为失败
        return !result.ExitRequested && result.ExitCode == 0;
    }

    static bool LooksLikeFile(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        try
        {
            if (File.Exists(text)) return true;

            // 带扩展名或路径分隔符、但文件不存在时，仍按文件处理，好让错误信息更明确
            return text.EndsWith(".bcs", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                || text.IndexOf('/') >= 0
                || text.IndexOf('\\') >= 0;
        }
        catch { return false; }
    }
}
