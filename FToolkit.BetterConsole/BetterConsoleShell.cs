using System;
using System.Text;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Editing;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Scripting;
using FToolkit.BetterConsole.Terminal;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole;

public sealed class BetterConsoleShell<S>
{
    readonly CommandRegistry<S> _registry;
    readonly BetterConsoleOptions<S> _options;
    readonly S _userState;

    public BetterConsoleShell(CommandRegistry<S> registry, BetterConsoleOptions<S> options)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userState = default(S) ?? throw new ArgumentNullException(nameof(_userState));
    }

    public BetterConsoleShell(CommandRegistry<S> registry, BetterConsoleOptions<S> options, S userState)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userState = userState ?? throw new ArgumentNullException(nameof(userState));
    }

    /// <summary>
    /// 脚本解析器。默认 <see cref="DefaultScriptParser"/>，宿主可换成自己的
    /// <see cref="IScriptParser"/> 实现，<see cref="Run(string, ScriptRunOptions?)"/> 会用它。
    /// </summary>
    public IScriptParser Parser { get; set; } = DefaultScriptParser.Instance;

    // ===================== 进入交互主循环 =====================

    /// <summary>
    /// 进入交互式命令行循环。
    /// </summary>
    public void Run()
    {
        InitEnvironment();

        // 先同步别名，再交给编辑器：宿主不必重复写 select/delete/rm 这些规则。
        _registry.ApplyTo(_options.Schema);

        // 显式开关（默认关闭）：只有宿主主动打开才注册内置 run/echo/rem，绝不偷偷注册。
        if (_options.EnableScriptCommands) RegisterScriptCommands();

        if (!string.IsNullOrEmpty(_options.Banner))
        {
            Console.WriteLine(_options.Banner);
            Console.WriteLine();
        }

        RunStartupScript();

        var editor = new LineEditor
        {
            Prompt = _options.Prompt,
            // 提示符提供器需要 UserState：这里闭包捕获本次 shell 的用户状态。
            // 返回 null / 空串时交给 LineEditor 回退到 Prompt。
            PromptProvider = _options.PromptProvider is null
                ? null
                : () => _options.PromptProvider(_userState) ?? _options.Prompt,
            LivePrompt = _options.LivePrompt,
            MaxHistory = _options.MaxHistory,
            Highlighter = _options.Highlighter ?? new RuleBasedHighlighter(_options.Schema),
            CompletionSource = _registry.Suggest,
        };

        while (true)
        {
            string? line = editor.ReadLine();
            if (line is null) break;
            if (line.Trim().Length == 0) continue;

            var args = CommandLineParser.Split(line);
            if (args.Count == 0) continue;

            if (!_registry.Execute(args, line, _userState)) break;
        }

        if (!string.IsNullOrEmpty(_options.ExitMessage))
            Console.WriteLine(Ansi.Sgr(AnsiColor.BrightBlack) + _options.ExitMessage + Ansi.Reset);

        Console.Out.Flush();
    }

    // ===================== 直接执行脚本（不注册命令） =====================

    /// <summary>
    /// 直接执行一个脚本文件：按 <see cref="Parser"/> 的规则拆成多条命令逐条执行，
    /// 执行完就返回，不进入交互循环，也不会往注册表里塞任何内置命令。
    /// <para>文件不存在或读取失败时不抛异常，通过 <see cref="ScriptResult.Message"/> 反馈。</para>
    /// </summary>
    /// <param name="path">脚本文件路径（相对路径按当前工作目录解析）。</param>
    public ScriptResult Run(string path)
        => Run(path, options: null);

    /// <summary>直接执行脚本文件，并指定回显 / 遇错中止等选项。</summary>
    public ScriptResult Run(string path, ScriptRunOptions? options)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new ScriptResult { Message = "脚本路径为空" };

        InitEnvironment();
        _registry.ApplyTo(_options.Schema);

        var runner = new ScriptRunner<S>(_registry, Parser);
        ScriptResult result = runner.RunFile(path, _userState, options ?? DefaultScriptOptions());

        ReportScriptResult(result);
        return result;
    }

    /// <summary>
    /// 直接执行一段脚本文本（不当作文件路径）。适合 <c>--inline</c> 之类的场景。
    /// </summary>
    public ScriptResult RunText(string script)
        => RunText(script, options: null);

    /// <summary>直接执行一段脚本文本，并指定选项。</summary>
    public ScriptResult RunText(string script, ScriptRunOptions? options)
    {
        if (script is null) throw new ArgumentNullException(nameof(script));

        InitEnvironment();
        _registry.ApplyTo(_options.Schema);

        var runner = new ScriptRunner<S>(_registry, Parser);
        ScriptResult result = runner.RunScript(script, _userState, options ?? DefaultScriptOptions());

        ReportScriptResult(result);
        return result;
    }

    /// <summary>
    /// 命令行入口：给了参数就把它当脚本文件执行，否则进入交互循环。
    /// <para>便于 <c>Main(string[] args) =&gt; shell.Run(args)</c> 这种写法。</para>
    /// </summary>
    public ScriptResult? Run(string[] args)
    {
        if (args is null || args.Length == 0)
        {
            Run();
            return null;
        }

        return Run(args[0]);
    }

    ScriptRunOptions DefaultScriptOptions() => new()
    {
        Echo = _options.ScriptEcho,
        StopOnError = _options.ScriptStopOnError,
        ContinueOnExit = _options.ScriptContinueOnExit,
    };

    static void ReportScriptResult(ScriptResult result)
    {
        AnsiColor color = result.Failed > 0 ? AnsiColor.Yellow
                        : result.Message is not null ? AnsiColor.BrightRed
                        : AnsiColor.BrightBlack;

        Console.WriteLine(Ansi.Sgr(color) + "脚本结束：" + result
            + (result.Message is null ? string.Empty : $"（{result.Message}）") + Ansi.Reset);
        Console.Out.Flush();
    }

    // ===================== 可选的内置脚本命令（默认不启用） =====================

    /// <summary>
    /// 注册内置脚本命令 <c>run</c> / <c>echo</c> / <c>rem</c>，用于在交互输入里手工跑脚本。
    /// <para>
    /// <b>默认不会调用</b>：只有 <see cref="BetterConsoleOptions.EnableScriptCommands"/> 为 true
    /// 时 <see cref="Run()"/> 才会调用它；也可以由宿主自己显式调用一次。
    /// </para>
    /// <para>宿主已注册同名命令时跳过，不覆盖、不抛重复异常。</para>
    /// </summary>
    public void RegisterScriptCommands()
    {
        foreach (CommandInfo<S> command in ScriptCommands.Create(_registry, _options, Parser))
        {
            bool taken = false;
            foreach (string name in command.AllNames())
                if (_registry.TryGet(name, out _)) { taken = true; break; }

            if (taken) continue;
            _registry.Register(command);
        }
    }

    /// <summary>执行 BetterConsoleOptions.StartupScript 指定的启动脚本（可选）。</summary>
    void RunStartupScript()
    {
        string? path = _options.StartupScript;
        if (string.IsNullOrWhiteSpace(path)) return;

        var runner = new ScriptRunner<S>(_registry, Parser);
        ScriptResult result = runner.RunFile(path, _userState, DefaultScriptOptions());

        if (result.Message is not null || result.Failed > 0)
            Console.WriteLine(Ansi.Sgr(AnsiColor.Yellow) + "启动脚本：" + result + Ansi.Reset);
    }

    static void InitEnvironment()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        try { Console.InputEncoding = Encoding.UTF8; } catch { }
        Vt.Enable();
        Console.TreatControlCAsInput = true;
    }
}
