using System;
using System.Text;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Editing;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole;

public sealed class BetterConsoleShell<S>
{
    readonly CommandRegistry<S> _registry;
    readonly BetterConsoleOptions _options;
    readonly S _userState;

    public BetterConsoleShell(CommandRegistry<S> registry, BetterConsoleOptions options)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userState = default(S) ?? throw new ArgumentNullException(nameof(_userState));
    }

    public BetterConsoleShell(CommandRegistry<S> registry, BetterConsoleOptions options, S userState)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userState = userState ?? throw new ArgumentNullException(nameof(userState));
    }

    public void Run()
    {
        InitEnvironment();

        // 先同步别名，再交给编辑器：宿主不必重复写 select/delete/rm 这些规则。
        _registry.ApplyTo(_options.Schema);

        if (!string.IsNullOrEmpty(_options.Banner))
        {
            Console.WriteLine(_options.Banner);
            Console.WriteLine();
        }

        var editor = new LineEditor
        {
            Prompt = _options.Prompt,
            PromptProvider = _options.PromptProvider,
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

    static void InitEnvironment()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        try { Console.InputEncoding = Encoding.UTF8; } catch { }
        Vt.Enable();
        Console.TreatControlCAsInput = true;
    }
}
