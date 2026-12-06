using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Editing;
using FToolkit.BetterConsole.Terminal;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole.Scripting;

/// <summary>脚本执行结果。</summary>
public sealed class ScriptResult
{
    /// <summary>脚本里解析出的语句总数。</summary>
    public int Total { get; internal set; }

    /// <summary>实际执行成功的语句数。</summary>
    public int Executed { get; internal set; }

    /// <summary>抛异常的语句数（异常已被捕获并打印）。</summary>
    public int Failed { get; internal set; }

    /// <summary>true 表示某条命令要求退出（处理器返回 false），脚本提前结束。</summary>
    public bool ExitRequested { get; internal set; }

    /// <summary>中止原因，正常跑完为 null。</summary>
    public string? Message { get; internal set; }

    public override string ToString()
        => $"共 {Total} 条，执行 {Executed} 条，失败 {Failed} 条"
           + (ExitRequested ? "，已请求退出" : string.Empty);
}

/// <summary>脚本执行时的可调项。</summary>
public sealed class ScriptRunOptions
{
    /// <summary>执行前回显每条命令。默认 true（脚本非交互，回显便于定位）。</summary>
    public bool Echo { get; set; } = true;

    /// <summary>命令抛异常时中止脚本。默认 false（继续执行后续语句）。</summary>
    public bool StopOnError { get; set; }

    /// <summary>命令返回 false（要求退出）时是否继续执行后续语句。默认 false。</summary>
    public bool ContinueOnExit { get; set; }

    public static ScriptRunOptions Quiet => new() { Echo = false };
}

/// <summary>
/// 脚本执行器：把解析出来的一条条命令交给 <see cref="CommandRegistry{S}"/> 执行，
/// 复用同一份注册表和用户状态，因此脚本里的命令与手动输入完全等价。
/// </summary>
public sealed class ScriptRunner<S>
{
    /// <summary>脚本嵌套调用上限，防止 a 调 b、b 又调 a 造成栈溢出。</summary>
    public const int MaxDepth = 16;

    [ThreadStatic] static int _depth;

    readonly CommandRegistry<S> _registry;
    readonly IScriptParser _parser;

    /// <summary>用默认解析器构造。</summary>
    public ScriptRunner(CommandRegistry<S> registry)
        : this(registry, DefaultScriptParser.Instance) { }

    /// <summary>用自定义解析器构造（<paramref name="parser"/> 为 null 时回落默认解析器）。</summary>
    public ScriptRunner(CommandRegistry<S> registry, IScriptParser parser)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _parser = parser ?? DefaultScriptParser.Instance;
    }

    /// <summary>当前使用的解析器。</summary>
    public IScriptParser Parser => _parser;

    /// <summary>执行一段脚本文本（默认按 ; 与换行切分）。</summary>
    public ScriptResult RunScript(string script, S userState, ScriptRunOptions? options = null)
        => Run(_parser.Parse(script), userState, options);

    /// <summary>执行脚本文件。文件不存在时返回失败结果而不抛异常。</summary>
    public ScriptResult RunFile(string path, S userState, ScriptRunOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new ScriptResult { Message = "脚本路径为空" };

        try
        {
            string full = Path.GetFullPath(path);
            if (!File.Exists(full))
                return new ScriptResult { Message = $"脚本不存在：{full}" };

            string text = File.ReadAllText(full, Encoding.UTF8);
            return Run(_parser.Parse(text), userState, options);
        }
        catch (Exception ex)
        {
            return new ScriptResult { Message = "读取脚本失败：" + ex.Message };
        }
    }

    /// <summary>逐条执行已解析的语句。</summary>
    public ScriptResult Run(IReadOnlyList<ScriptStatement> statements, S userState,
                            ScriptRunOptions? options = null)
    {
        options ??= new ScriptRunOptions();
        var result = new ScriptResult { Total = statements?.Count ?? 0 };

        if (statements is null || statements.Count == 0)
        {
            result.Message = "脚本为空";
            return result;
        }

        if (_depth >= MaxDepth)
        {
            result.Message = $"脚本嵌套过深（上限 {MaxDepth} 层）";
            Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed) + result.Message + Ansi.Reset);
            return result;
        }

        _depth++;
        try
        {
            foreach (ScriptStatement statement in statements)
            {
                if (options.Echo)
                    Console.WriteLine(Ansi.Sgr(AnsiColor.BrightBlack)
                        + $"[{statement.Line}] " + Ansi.Reset
                        + Ansi.Sgr(AnsiColor.Cyan) + statement.Text + Ansi.Reset);

                List<string> args;
                try
                {
                    args = CommandLineParser.Split(statement.Text);
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed, true)
                        + $"第 {statement.Line} 行解析失败：{ex.Message}" + Ansi.Reset);
                    if (options.StopOnError) { result.Message = "解析失败"; break; }
                    continue;
                }

                if (args.Count == 0) continue;

                bool keepGoing;
                try
                {
                    keepGoing = _registry.Execute(args, statement.Text, userState);
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed, true)
                        + $"第 {statement.Line} 行执行失败：{ex.GetType().Name}: {ex.Message}" + Ansi.Reset);
                    if (options.StopOnError)
                    {
                        result.Message = $"第 {statement.Line} 行执行失败";
                        break;
                    }
                    continue;
                }

                result.Executed++;

                if (!keepGoing && !options.ContinueOnExit)
                {
                    result.ExitRequested = true;
                    result.Message = $"第 {statement.Line} 行命令要求退出";
                    break;
                }
            }
        }
        finally
        {
            _depth--;
        }

        return result;
    }
}
