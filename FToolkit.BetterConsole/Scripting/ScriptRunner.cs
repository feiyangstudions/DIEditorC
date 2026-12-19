using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Editing;
using FToolkit.BetterConsole.Highlighting;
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

    /// <summary>
    /// 退出码：<b>失败条数的总和</b>（含嵌套脚本里失败的语句），全部成功为 0。
    /// 宿主可直接 <c>Environment.ExitCode = result.ExitCode</c>。
    /// </summary>
    public int ExitCode { get; internal set; }

    /// <summary>true 表示某条命令要求退出（处理器返回 false），脚本提前结束。</summary>
    public bool ExitRequested { get; internal set; }

    /// <summary>中止原因，正常跑完为 null。</summary>
    public string? Message { get; internal set; }

    /// <summary>是否整体成功（没有失败、没有中止原因）。</summary>
    public bool Success => ExitCode == 0 && Message is null;

    public override string ToString()
        => $"共 {Total} 条，执行 {Executed} 条，失败 {Failed} 条"
           + (ExitRequested ? "，已请求退出" : string.Empty);
}

/// <summary>脚本执行时的可调项。</summary>
public sealed class ScriptRunOptions
{
    /// <summary>
    /// 执行前回显「提示符 + 命令」这一行（与手动输入一致）。默认 true。
    /// <para>false 时既不打印提示符也不打印命令本身。</para>
    /// </summary>
    public bool Echo { get; set; } = true;

    /// <summary>
    /// 是否显示命令的输出。默认 true。
    /// <para>false 时命令写入 <see cref="Console.Out"/> 的内容全部丢弃。</para>
    /// </summary>
    public bool EchoOutput { get; set; } = true;

    /// <summary>命令抛异常时中止脚本。默认 false（继续执行后续语句）。</summary>
    public bool StopOnError { get; set; }

    /// <summary>命令返回 false（要求退出）时是否继续执行后续语句。默认 false。</summary>
    public bool ContinueOnExit { get; set; }

    /// <summary>本脚本使用的解析器；null 表示沿用 <see cref="ScriptRunner{S}"/> 构造时传入的解析器。</summary>
    public IScriptParser? Parser { get; set; }

    /// <summary>拆参数时使用的转义设置；null 表示不处理任何转义。</summary>
    public EscapingSettings? Escaping { get; set; }

    /// <summary>回显命令时用来上色（与交互输入同一套规则）；null 表示纯文本回显。</summary>
    public IHighlighter? Highlighter { get; set; }

    /// <summary>取当前提示符文本；null 表示回显时不打印提示符。</summary>
    public Func<string>? PromptProvider { get; set; }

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

    /// <summary>线程内累计失败数，用来算出「含嵌套」的退出码。</summary>
    [ThreadStatic] static int _failureCounter;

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
    {
        IScriptParser parser = options?.Parser ?? _parser;
        return Run(parser.Parse(script), userState, options);
    }

    /// <summary>执行脚本文件。文件不存在时返回失败结果而不抛异常。</summary>
    public ScriptResult RunFile(string path, S userState, ScriptRunOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new ScriptResult { Message = "脚本路径为空", ExitCode = 1 };

        try
        {
            string full = Path.GetFullPath(path);
            if (!File.Exists(full))
                return new ScriptResult { Message = $"脚本不存在：{full}", ExitCode = 1 };

            string text = File.ReadAllText(full, Encoding.UTF8);
            return RunScript(text, userState, options);
        }
        catch (Exception ex)
        {
            return new ScriptResult { Message = "读取脚本失败：" + ex.Message, ExitCode = 1 };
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

        if (ScriptScope.Depth >= MaxDepth)
        {
            result.Message = $"脚本嵌套过深（上限 {MaxDepth} 层）";
            result.ExitCode = 1;
            Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed) + result.Message + Ansi.Reset);
            return result;
        }

        // 记下现在的累计失败数，跑完相减就是「本级 + 嵌套」的失败总数
        int failureBase = _failureCounter;

        ScriptScope.Depth++;
        bool savedBlankFlag = ScriptScope.SuppressTrailingBlankLine;
        // 不回显命令时，命令后那个用于分隔的空行也一并去掉
        ScriptScope.SuppressTrailingBlankLine = !options.Echo;

        try
        {
            foreach (ScriptStatement statement in statements)
            {
                if (options.Echo) EchoCommand(statement.Text, options);

                List<string> args;
                try
                {
                    args = CommandLineParser.Split(statement.Text, options.Escaping);
                }
                catch (Exception ex)
                {
                    Fail(result, $"解析失败：{ex.Message}");
                    if (options.StopOnError) { result.Message = $"第 {statement.Line} 行解析失败"; break; }
                    continue;
                }

                if (args.Count == 0) continue;

                bool keepGoing;
                try
                {
                    keepGoing = options.EchoOutput
                        ? _registry.Execute(args, statement.Text, userState)
                        : ExecuteSilently(args, statement.Text, userState);
                }
                catch (Exception ex)
                {
                    Fail(result, $"{ex.GetType().Name}: {ex.Message}");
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
            ScriptScope.Depth--;
            ScriptScope.SuppressTrailingBlankLine = savedBlankFlag;
            result.ExitCode = _failureCounter - failureBase;
            Console.Out.Flush();
        }

        return result;
    }

    /// <summary>要求不显示输出时执行一条命令：期间丢弃 Console.Out 的全部写入。</summary>
    bool ExecuteSilently(IReadOnlyList<string> args, string rawLine, S userState)
    {
        using (ConsoleOutputGate.Suppress())
            return _registry.Execute(args, rawLine, userState);
    }

    static void Fail(ScriptResult result, string detail)
    {
        result.Failed++;
        _failureCounter++;
        Console.WriteLine(Ansi.Sgr(AnsiColor.BrightRed, true) + detail + Ansi.Reset);
    }

    /// <summary>按 cmd 风格回显一条命令：先提示符，再命令（可上色），然后换行。</summary>
    static void EchoCommand(string text, ScriptRunOptions options)
    {
        var sb = new StringBuilder(128);

        string prompt = options.PromptProvider?.Invoke() ?? string.Empty;
        if (prompt.Length > 0) sb.Append(prompt);

        sb.Append(Highlight(text, options.Highlighter));
        sb.Append(Ansi.NewLine);

        Console.Out.Write(sb.ToString());
        Console.Out.Flush();
    }

    /// <summary>用与交互输入相同的高亮规则给命令上色；没有高亮器时原样返回。</summary>
    static string Highlight(string text, IHighlighter? highlighter)
    {
        if (highlighter is null || text.Length == 0) return text;

        IReadOnlyList<Token> tokens;
        try { tokens = highlighter.Tokenize(text); }
        catch { return text; }
        if (tokens is null || tokens.Count == 0) return text;

        var sb = new StringBuilder(text.Length + 32);
        int covered = 0;

        foreach (Token token in tokens)
        {
            int start = Math.Max(0, Math.Min(token.Start, text.Length));
            int end = Math.Max(start, Math.Min(token.End, text.Length));

            // 高亮器漏掉的区间用原样文本补齐，保证回显内容与脚本完全一致
            if (start > covered) sb.Append(text, covered, start - covered);
            if (end <= start) continue;

            sb.Append(Ansi.Sgr(token.Color, token.Bold));
            sb.Append(text, start, end - start);
            sb.Append(Ansi.Reset);
            covered = end;
        }

        if (covered < text.Length) sb.Append(text, covered, text.Length - covered);
        return sb.ToString();
    }
}
