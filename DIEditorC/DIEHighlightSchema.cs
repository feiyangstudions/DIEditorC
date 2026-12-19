using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Terminal;

namespace DIEditorC;

/// <summary>本程序的高亮方案：加词、改色都在这里。</summary>
internal static class DIEHighlightSchema
{
    public static HighlightSchema Create() => HighlightSchema.CreateDefault()
        // 基础色：未命中规则时按类型取
        .SetColor(TokenKind.Command, AnsiColor.BrightWhite, true)
        .SetColor(TokenKind.Parameter, AnsiColor.BrightBlack)
        .SetColor(TokenKind.String, AnsiColor.Green)
        .SetColor(TokenKind.Number, AnsiColor.White)
        .SetColor(TokenKind.Variable, AnsiColor.Cyan)
        .SetColor(TokenKind.Operator, AnsiColor.Magenta)
        .SetColor(TokenKind.Redirect, AnsiColor.Magenta)
        .SetColor(TokenKind.Comment, AnsiColor.BrightBlack)
        .SetColor(TokenKind.Error, AnsiColor.BrightRed)

        // 命令：蓝色
        .Add("sel", TokenKind.Command, AnsiColor.Blue, true)
        .Add("select", TokenKind.Command, AnsiColor.Blue, true)
        .Add("cd", TokenKind.Command, AnsiColor.Blue, true)
        .Add("changedir", TokenKind.Command, AnsiColor.Blue, true)
        .Add("set", TokenKind.Command, AnsiColor.Blue, true)
        .Add("del", TokenKind.Command, AnsiColor.Blue, true)
        .Add("delete", TokenKind.Command, AnsiColor.Blue, true)
        .Add("rm", TokenKind.Command, AnsiColor.Blue, true)
        .Add("remove", TokenKind.Command, AnsiColor.Blue, true)
        .Add("showraw", TokenKind.Command, AnsiColor.Blue, true)
        .Add("save", TokenKind.Command, AnsiColor.Blue, true)
        .Add("saveas", TokenKind.Command, AnsiColor.Blue, true)
        .Add("import", TokenKind.Command, AnsiColor.Blue, true)
        .Add("importfrom", TokenKind.Command, AnsiColor.Blue, true)
        .Add("findis", TokenKind.Command, AnsiColor.Blue, true)
        .Add("buildist", TokenKind.Command, AnsiColor.Blue, true)
        .AddArgumentsAt("set", 0, AnsiColor.BrightBlue, false, "name", "icon", "iconindex", "infotip", "filenames")
        .AddArgumentsAt("del", 0, AnsiColor.BrightBlue, false, "name", "icon", "iconindex", "infotip", "filenames")
        .AddArgumentsAt("delete", 0, AnsiColor.BrightBlue, false, "name", "icon", "iconindex", "infotip", "filenames")
        .AddArgumentsAt("findis", 0, AnsiColor.BrightBlue, false, "index", "value")
        .AddWhen(AnsiColor.BrightBlue, false, new HighlightRuleBuilder()
            .ApplyTo("set")
            .ArgumentIndex(1)
            .If((ctx) => ctx.PreviousArgument == "filenames")
            .Highlight("add", "remove", "ren")
            .Build())

        // 只读命令：亮蓝色
        .Add("help", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("?", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("cls", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("clear", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("typelist", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("showtype", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("printraw", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("print", TokenKind.Command, AnsiColor.BrightBlue)
        .Add("echo", TokenKind.Command, AnsiColor.BrightBlue)

        // 退出：红色
        .Add("exit", TokenKind.Command, AnsiColor.Red, true)
        .Add("quit", TokenKind.Command, AnsiColor.Red, true)
        .Add("q", TokenKind.Command, AnsiColor.Red, true)

        // 模式命令：绿色
        .Add("edit", TokenKind.Command, AnsiColor.Green, true)
        .Add("editmode", TokenKind.Command, AnsiColor.Green, true)
        .Add("selmode", TokenKind.Command, AnsiColor.Green, true)
        .Add("selectmode", TokenKind.Command, AnsiColor.Green, true)
        .Add("gen", TokenKind.Command, AnsiColor.Green, true)
        .Add("generate", TokenKind.Command, AnsiColor.Green, true)
        .Add("generatemode", TokenKind.Command, AnsiColor.Green, true)
        .Add("genmode", TokenKind.Command, AnsiColor.Green, true);
}
