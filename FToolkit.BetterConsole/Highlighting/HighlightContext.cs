using System;
using System.Collections.Generic;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>
/// 条件高亮在判断时能拿到的上下文快照。
/// 所有成员都在分词阶段算出，判断期间只读，因此可以放心地在 <c>If</c> 委托里使用。
/// </summary>
public sealed class HighlightContext
{
    /// <summary>整行原文。</summary>
    public string Line { get; }

    /// <summary>当前正在判定颜色的词（引号原样保留）。</summary>
    public string Word { get; }

    /// <summary>true 表示当前词是命令名本身（命令名不会参与条件高亮）。</summary>
    public bool IsCommand { get; }

    /// <summary>
    /// 当前词是本段命令里的第几个位置参数（0 起）。命令名为 -1。
    /// -v / --help 这类开关不占位置，因此序号不会因为开关而错位。
    /// </summary>
    public int Index { get; }

    /// <summary>当前词所属命令（已做别名归一化，可能为 null）。</summary>
    public string? Command { get; }

    /// <summary>当前命令在命令行里实际输入的名字（可能是别名）。</summary>
    public string? RawCommand { get; }

    /// <summary>本段命令的全部位置参数（不含命令名与 -x 开关），按出现顺序。</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>
    /// 上一个参数（紧邻当前词之前的那一个位置参数）。
    /// 已经是第一个参数或没有参数时为空字符串，用 <see cref="HasPreviousArgument"/> 判断是否存在。
    /// <para>例：<c>set filename add</c> 判定 add 时，PreviousArgument == "filename"。</para>
    /// </summary>
    public string PreviousArgument { get; }

    /// <summary>是否存在上一个参数。</summary>
    public bool HasPreviousArgument => PreviousArgument.Length > 0;

    /// <summary>
    /// 上一个参数的非空形态；没有上一个参数时返回 null。
    /// </summary>
    public string? PreviousArgumentOrNull => HasPreviousArgument ? PreviousArgument : null;

    /// <summary>
    /// <b>兼容保留</b>，语义与 <see cref="PreviousArgument"/> 相同（“Last”= 上一个，不是“最后一个”）。
    /// 唯一差别：当前词是第一个参数（<see cref="Index"/> 为 0）时返回命令名而不是空字符串，
    /// 方便沿用早期写法 <c>ctx.LastArgument == "set"</c>。
    /// 新代码建议直接用 <see cref="PreviousArgument"/>。
    /// </summary>
    public string LastArgument { get; }

    /// <summary>下一个参数；没有则 null。</summary>
    public string? NextArgument { get; }

    /// <summary>第一个参数；没有则空字符串。</summary>
    public string FirstArgument => Arguments.Count > 0 ? Arguments[0] : string.Empty;

    /// <summary>最后一个参数；没有则空字符串。</summary>
    public string LastOfArguments => Arguments.Count > 0 ? Arguments[^1] : string.Empty;

    /// <summary>参数个数。</summary>
    public int ArgumentCount => Arguments.Count;

    /// <summary>
    /// 构造上下文快照。
    /// <paramref name="lastArgument"/> 与 <paramref name="nextArgument"/> 可以传 null，
    /// 传 null 时会按 <paramref name="arguments"/> + <paramref name="index"/> 自动推算。
    /// </summary>
    public HighlightContext(
        string line,
        string word,
        bool isCommand,
        int index,
        string? command,
        string? rawCommand,
        IReadOnlyList<string> arguments,
        string? lastArgument = null,
        string? nextArgument = null)
    {
        Line = line ?? string.Empty;
        Word = word ?? string.Empty;
        IsCommand = isCommand;
        Index = index;
        Command = command;
        RawCommand = rawCommand;
        Arguments = arguments ?? Array.Empty<string>();

        // 上一个参数：只认位置参数，不把命令名当成参数
        PreviousArgument = lastArgument
            ?? (index > 0 && index - 1 < Arguments.Count
                    ? Arguments[index - 1]
                    : string.Empty);

        // 兼容层：第一个参数时回落到命令名
        LastArgument = PreviousArgument.Length > 0
            ? PreviousArgument
            : (index == 0 ? (rawCommand ?? command ?? string.Empty) : string.Empty);

        NextArgument = nextArgument
            ?? (index >= 0 && index + 1 < Arguments.Count ? Arguments[index + 1] : null);
    }

    /// <summary>取第 position 个参数；越界返回 null。position 为 0 起。</summary>
    public string? ArgumentAt(int position)
        => position >= 0 && position < Arguments.Count ? Arguments[position] : null;

    /// <summary>命令（别名优先于主名）是否为 word，大小写不敏感。</summary>
    public bool IsCommandOf(string word)
        => (!string.IsNullOrEmpty(Command) && string.Equals(Command, word, StringComparison.OrdinalIgnoreCase))
           || (!string.IsNullOrEmpty(RawCommand) && string.Equals(RawCommand, word, StringComparison.OrdinalIgnoreCase));

    public override string ToString()
        => $"{(IsCommand ? "(command)" : Command)}[{Index}]={Word}"
           + (HasPreviousArgument ? $" prev={PreviousArgument}" : string.Empty);
}
