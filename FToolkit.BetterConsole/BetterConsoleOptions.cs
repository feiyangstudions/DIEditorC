using FToolkit.BetterConsole.Highlighting;

namespace FToolkit.BetterConsole;

public sealed class BetterConsoleOptions
{
    public string Prompt { get; set; } = "> ";
    public string? Banner { get; set; }
    public string ExitMessage { get; set; } = string.Empty;
    public int MaxHistory { get; set; } = 200;

    /// <summary>配色与规则表；默认值只定义各类型的基础色，不含具体词。</summary>
    public HighlightSchema Schema { get; set; } = HighlightSchema.CreateDefault();

    /// <summary>置空则用 RuleBasedHighlighter(Schema)。</summary>
    public IHighlighter? Highlighter { get; set; }
    public Func<string>? PromptProvider { get; set; }
    public bool LivePrompt { get; set; }
}
