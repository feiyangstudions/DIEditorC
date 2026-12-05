using FToolkit.BetterConsole;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Terminal;
using DIEditor.Core;

namespace DIEditorC;

internal class DIEditorC
{
    public static readonly DIEditorC CurrentEditor = new DIEditorC();

    public volatile string CurrentDirectory = Environment.CurrentDirectory;
    public volatile DIEModes CurrentState = DIEModes.Select;
    public volatile DIContent dIContent = new DIContent();

    public static void Main(string[] args)
    {
        if (args.Length == 0) RunConsole();
    }

    private static void RunConsole()
    {
        var registry = new CommandRegistry<DIEState>();
        DIECommands.Register(registry);

        var options = new BetterConsoleOptions
        {
            Prompt = "DI > ",
            PromptProvider = () =>
                Ansi.Sgr(AnsiColor.Cyan, true) + "DI "+ Ansi.Reset + "["
                + Ansi.Sgr(AnsiColor.BrightBlue) + CurrentEditor.CurrentState.ToString().ToCharArray()[0]
                + Ansi.Reset + "] "
                + CurrentEditor.CurrentDirectory + "> ",
            Banner = Ansi.Sgr(AnsiColor.Cyan, true) + "DIEditor" + Ansi.Reset
                   + Ansi.Sgr(AnsiColor.BrightBlack) + "  — desktop.ini编辑器 终端版本" + Ansi.Reset,
            ExitMessage = "正在退出 DIEditorC ...",
            Schema = DIEHighlightSchema.Create(),
        };

        registry.WarnMissingRules(options.Schema);

        new BetterConsoleShell<DIEState>(registry, options, new DIEState()).Run();
    }
}
