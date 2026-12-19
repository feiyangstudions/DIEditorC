using System;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Scripting;
using FToolkit.BetterConsole.Util;

namespace FToolkit.BetterConsole;

public sealed class BetterConsoleOptions<S>
{
    public string Prompt { get; set; } = "> ";
    public string? Banner { get; set; }
    public string ExitMessage { get; set; } = string.Empty;
    public int MaxHistory { get; set; } = 200;

    /// <summary>配色与规则表；默认值只定义各类型的基础色，不含具体词。</summary>
    public HighlightSchema Schema { get; set; } = HighlightSchema.CreateDefault();

    /// <summary>置空则用 RuleBasedHighlighter(Schema)。</summary>
    public IHighlighter? Highlighter { get; set; }

    /// <summary>
    /// 动态提示符提供器。<b>输入为 UserState</b>（即 <c>BetterConsoleShell&lt;S&gt;</c> 构造时传入的
    /// 用户状态对象），返回要显示的提示符文本；返回 null 时回退到 <see cref="Prompt"/>。
    /// <para>
    /// 选项类本身是泛型 <c>BetterConsoleOptions&lt;S&gt;</c>，<c>S</c> 就是 UserState 类型，
    /// 因此这里能直接用强类型签名。等价的简写形式 <see cref="SetPromptProvider(Func{S, string})"/>：
    /// <code>
    /// options.SetPromptProvider(s =&gt; $"({s.Count})&gt; ");
    /// </code>
    /// </para>
    /// <para>
    /// <b>注意：委托签名已变更</b>（原为无参 <c>Func&lt;string&gt;</c>）。
    /// 旧写法 <c>options.PromptProvider = () =&gt; "...";</c> 需改为
    /// <c>options.PromptProvider = _ =&gt; "...";</c>。
    /// </para>
    /// <para>
    /// 交互循环每读一行都会重新取值（不再只在启动时取一次），
    /// 因此命令内部通过 <c>ctx.Options.PromptProvider</c> 修改后立刻生效。
    /// </para>
    /// </summary>
    public Func<S, string?>? PromptProvider { get; set; }

    /// <summary>
    /// 便捷设置 <see cref="PromptProvider"/>，省掉 <c>_ =&gt;</c> 这类占位写法。
    /// <para>
    /// 类型参数与选项类一致（<c>BetterConsoleOptions&lt;S&gt;</c>），所以不再有"类型不匹配"分支。
    /// 返回 null 时仍回退到 <see cref="Prompt"/>。
    /// </para>
    /// </summary>
    /// <param name="provider">接收 UserState、返回提示符文本的委托。</param>
    public void SetPromptProvider(Func<S, string> provider)
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        PromptProvider = state => provider(state);
    }

    /// <summary>true 时每次重绘都重新取值（可用于异步状态显示），默认只在出现提示符时取一次。</summary>
    public bool LivePrompt { get; set; }

    /// <summary>取当前应显示的提示符文本：优先 <see cref="PromptProvider"/>，其次 <see cref="Prompt"/>。</summary>
    public string GetPrompt(S userState)
    {
        try { return PromptProvider?.Invoke(userState) ?? Prompt; }
        catch { return Prompt; }
    }

    // ================= 转义设置（新增） =================

    /// <summary>
    /// 命令行转义设置。<b>默认 null，表示不做任何转义</b>（引号内外都按原始字符处理），
    /// 这也是 2.0 起的新默认行为。
    /// <para>
    /// 需要转义时显式赋值，引号内外可分别开关、分别指定转义符：
    /// <code>
    /// EscapingSettings = new EscapingSettings
    /// {
    ///     EscapeCharacter = '\0',
    ///     Enabled = false,                 // 字符串外不处理
    ///     EscapeCharacterInString = '`',
    ///     EnabledInString = true,          // 字符串内用 ` 作转义符
    ///     Rules = EscapeSequenceRules.CreateDefault(),
    /// }
    /// </code>
    /// </para>
    /// <para>
    /// <b>行为变更提示</b>：1.x 版在双引号内硬编码了 <c>\n \\t \\r \" \\</c> 转义。
    /// 需要保留旧行为的宿主请显式赋值 <see cref="FToolkit.BetterConsole.EscapingSettings.Legacy"/>。
    /// </para>
    /// </summary>
    public EscapingSettings? EscapingSettings { get; set; }

    // ================= 脚本支持（新增，原有属性不变） =================

    /// <summary>
    /// 是否注册内置脚本命令（run / script / source / . 、echo、rem）。
    /// <para>
    /// <b>默认 false</b>：框架不会自动注册任何命令。脚本改用
    /// <see cref="BetterConsoleShell{S}.Run(string)"/> 直接执行，注册表里不需要存在 run。
    /// </para>
    /// <para>
    /// 置为 true 时，<see cref="BetterConsoleShell{S}.Run()"/> 会额外注册这几个命令，
    /// 便于在交互输入里手工 <c>run 文件</c>；宿主也可直接调用
    /// <c>RegisterScriptCommands()</c> 手动注册。宿主已有同名命令时不覆盖。
    /// </para>
    /// </summary>
    public bool EnableScriptCommands { get; set; }

    /// <summary>执行脚本时回显每条命令。默认 true。与 <see cref="RunShowPrompt"/> 同时为 true 才回显。</summary>
    public bool ScriptEcho { get; set; } = true;

    /// <summary>
    /// 执行脚本时是否显示「提示符 + 命令」这一行，效果与手动输入一致。默认 true。
    /// <para>置为 false 时既<b>不打印提示符</b>也<b>不打印命令本身</b>，只剩命令输出。</para>
    /// </summary>
    public bool RunShowPrompt { get; set; } = true;

    /// <summary>
    /// 执行脚本时是否显示命令的输出。默认 true。
    /// <para>置为 false 时命令写入标准输出的内容全部丢弃，屏幕上只剩「提示符 + 命令」。</para>
    /// </summary>
    public bool RunEchoOutput { get; set; } = true;

    /// <summary>脚本中某条命令抛异常时中止整个脚本。默认 false，继续执行后续语句。</summary>
    public bool ScriptStopOnError { get; set; }

    /// <summary>脚本中命令请求退出（返回 false）时，是否继续执行剩余语句。默认 false。</summary>
    public bool ScriptContinueOnExit { get; set; }

    /// <summary>
    /// 启动后自动执行的启动脚本路径（可选）。为空则不执行。
    /// 内容是普通命令行文本，支持分号 / 换行分隔。
    /// </summary>
    public string? StartupScript { get; set; }

    /// <summary>
    /// 按当前选项生成一份脚本执行选项。
    /// <para>交互循环、<see cref="BetterConsoleShell{S}.Run(string)"/>、
    /// <c>ctx.Run()</c>、内置 run 命令都复用这里，保证行为一致。</para>
    /// </summary>
    /// <param name="parser">解析器（决定 <c>ctx.Run("a; b")</c> 怎么拆语句），可为 null。</param>
    /// <param name="userState">当前用户状态，用于渲染提示符。</param>
    /// <param name="highlighter">用于给回显的命令上色，可为 null。</param>
    public ScriptRunOptions CreateScriptRunOptions(IScriptParser? parser, S userState,
                                                  IHighlighter? highlighter = null) => new()
    {
        // 旧开关 ScriptEcho 与新开关 RunShowPrompt 是「与」的关系：
        // 任一为 false 都不回显，两边默认都是 true，旧代码行为不变。
        Echo = RunShowPrompt && ScriptEcho,
        EchoOutput = RunEchoOutput,
        StopOnError = ScriptStopOnError,
        ContinueOnExit = ScriptContinueOnExit,
        Parser = parser,
        Escaping = EscapingSettings,
        Highlighter = highlighter,
        PromptProvider = () => GetPrompt(userState),
    };
}