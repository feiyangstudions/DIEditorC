using FToolkit.BetterConsole;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Terminal;

namespace DIEditorC;

internal class DIEditorC
{
    public static void Main(string[] args)
    {
        if (args.Length == 0) RunConsole();
        else
        {
            foreach (string arg in args)
            {
                if (File.Exists(arg))
                {
                    if (Path.GetExtension(arg).ToLower() == ".dics")
                    {
                        try
                        {
                            RunConsole(arg);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"执行脚本 {arg} 时发生错误：{ex.Message}");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"不支持的文件类型：{arg}");
                    }
                }
            }
        }
    }

    private static void RunConsole(string script = "")
    {
        var registry = new CommandRegistry<DIEState>();
        DIECommands.Register(registry);
        DIEState state = new DIEState();

        var options = new BetterConsoleOptions<DIEState>
        {
            Prompt = "DI > ",
            PromptProvider = (state) =>
                Ansi.Sgr(AnsiColor.Cyan, true) + "DI " + Ansi.Reset + "["
                + Ansi.Sgr(AnsiColor.BrightBlue) + state.CurrentState.ToString().ToCharArray()[0]
                + Ansi.Reset + "] "
                + state.CurrentDirectory + "> ",
            Banner = Ansi.Sgr(AnsiColor.Cyan, true) + "DIEditor" + Ansi.Reset
                   + Ansi.Sgr(AnsiColor.BrightBlack) + " - desktop.ini编辑器 终端版本" + Ansi.Reset,
            ExitMessage = "正在退出 DIEditorC ...",
            Schema = DIEHighlightSchema.Create(),
            EscapingSettings = new EscapingSettings
            {
                Enabled = false,
                EscapeCharacterInString = '`',
                EnabledInString = true,
                Rules = DIEEscapeSequenceRules.Create()
            }
        };

        registry.WarnMissingRules(options.Schema);

        if (string.IsNullOrEmpty(script))
            new BetterConsoleShell<DIEState>(registry, options, state).Run();
        else
            new BetterConsoleShell<DIEState>(registry, options, state).Run(script);
    }
}
