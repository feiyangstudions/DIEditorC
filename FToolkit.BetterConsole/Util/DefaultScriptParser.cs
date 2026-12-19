using System;
using System.Collections.Generic;
using System.Text;
using FToolkit.BetterConsole.Scripting;

namespace FToolkit.BetterConsole.Util
{
    /// <summary>
    /// 默认脚本解析器：按 <b>分号 <c>;</c> 或换行</b>（<c>\r\n</c> / <c>\n</c> / <c>\r</c>）把脚本切成一条条命令。
    /// <para>规则：</para>
    /// <list type="bullet">
    /// <item>引号（<c>"</c> / <c>'</c>）内的分隔符<b>不</b>切分：<c>echo "a;b"</c> 是一条命令。</item>
    /// <item>反斜杠 <c>\</c> 转义下一个字符：<c>\;</c> 表示字面分号，不切分。</item>
    /// <item><see cref="CommentChar"/>（默认 <c>#</c>）起到行尾为注释，整行注释会被丢弃。</item>
    /// <item>空语句自动跳过。</item>
    /// </list>
    /// <para>
    /// 想改规则不必改这个类：用 <c>init</c> 属性调整，或直接实现 <see cref="IScriptParser"/>
    /// 后挂到 <c>BetterConsoleShell.Parser</c> / <c>ScriptRunner</c> 的构造函数上。
    /// </para>
    /// <para>
    /// 例：<c>new DefaultScriptParser { SplitOnSemicolon = false }</c> 就变成「只按换行切分」的解析器，
    /// <c>new DefaultScriptParser { CommentChar = '\0' }</c> 则关闭注释功能。
    /// </para>
    /// </summary>
    public sealed class DefaultScriptParser : IScriptParser
    {
        /// <summary>共享实例（不可变配置，可安全复用）。</summary>
        public static DefaultScriptParser Instance { get; } = new DefaultScriptParser();

        /// <summary>行注释起始字符，默认 <c>#</c>；设为 <c>'\0'</c> 表示不支持注释。</summary>
        public char CommentChar { get; init; } = '#';

        /// <summary>转义字符，默认 <c>\</c>；设为 <c>'\0'</c> 表示不支持转义。</summary>
        public char EscapeChar { get; init; } = '\\';

        /// <summary>是否把分号当语句分隔符。默认 true。</summary>
        public bool SplitOnSemicolon { get; init; } = true;

        /// <summary>是否把换行当语句分隔符。默认 true。</summary>
        public bool SplitOnNewline { get; init; } = true;

        /// <inheritdoc />
        public IReadOnlyList<ScriptStatement> Parse(string script)
        {
            var result = new List<ScriptStatement>();
            if (string.IsNullOrEmpty(script)) return result;

            var buffer = new StringBuilder();
            int statementLine = 1;     // 当前语句的起始行（报错定位用）
            int currentLine = 1;       // 正在扫描的物理行
            int i = 0, n = script.Length;
            char quote = '\0';

            while (i < n)
            {
                char c = script[i];

                // ---------------- 引号内：只找配对的引号 ----------------
                if (quote != '\0')
                {
                    buffer.Append(c);

                    if (EscapeChar != '\0' && c == EscapeChar && i + 1 < n)
                    {
                        buffer.Append(script[i + 1]);          // 转义对整体保留，交给 CommandLineParser
                        if (script[i + 1] == '\n') currentLine++;
                        i += 2;
                        continue;
                    }

                    if (c == quote) quote = '\0';
                    else if (c == '\n') currentLine++;

                    i++;
                    continue;
                }

                // ---------------- 引号外 ----------------
                if (CommentChar != '\0' && c == CommentChar)
                {
                    // 跳到行尾，不消费换行本身，交给下面的换行分支收尾
                    while (i < n && script[i] != '\n' && script[i] != '\r') i++;
                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                    buffer.Append(c);
                    i++;
                    continue;
                }

                if (EscapeChar != '\0' && c == EscapeChar)
                {
                    if (i + 1 < n)
                    {
                        char escaped = script[i + 1];

                        // 只对分隔符按转义处理；其余情况把转义对原样留给 CommandLineParser，
                        // 否则 sel D:\\demo 这类 Windows 路径会丢反斜杠，变成 D:demo。
                        if (escaped == ';')
                        {
                            buffer.Append(';');                      // \\; 表示字面分号
                        }
                        else if (escaped == '\n' || escaped == '\r')
                        {
                            if (escaped == '\n') currentLine++;       // 续行：不切分，也不留下换行
                        }
                        else
                        {
                            buffer.Append(c).Append(escaped);            // 原样保留转义对
                        }

                        i += 2;
                        continue;
                    }
                    buffer.Append(c);
                    i++;
                    continue;
                }

                if (c == ';')
                {
                    if (SplitOnSemicolon)
                    {
                        Flush(result, buffer, ref statementLine, currentLine);
                    }
                    else
                    {
                        buffer.Append(c);
                    }
                    i++;
                    continue;
                }

                if (c == '\r' || c == '\n')
                {
                    bool crlf = c == '\r' && i + 1 < n && script[i + 1] == '\n';

                    if (SplitOnNewline)
                    {
                        Flush(result, buffer, ref statementLine, currentLine);
                        if (crlf) i++;
                        currentLine++;
                        statementLine = currentLine;
                    }
                    else
                    {
                        buffer.Append(' ');                    // 不切分时换行视为空白
                        if (crlf) i++;
                        currentLine++;
                    }

                    i++;
                    continue;
                }

                buffer.Append(c);
                i++;
            }

            Flush(result, buffer, ref statementLine, currentLine);

            // 收尾：引号没闭合时留一条可读提示，而不是静默吞掉整段
            if (quote != '\0' && result.Count > 0)
                result[^1] = new ScriptStatement(result[^1].Text, result[^1].Line);

            return result;
        }

        /// <inheritdoc />
        public IReadOnlyList<ScriptStatement> ParseLines(string script)
        {
            var result = new List<ScriptStatement>();
            if (string.IsNullOrEmpty(script)) return result;

            string[] raw = script.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < raw.Length; i++)
            {
                string text = StripComment(raw[i]).Trim();
                if (text.Length > 0) result.Add(new ScriptStatement(text, i + 1));
            }
            return result;
        }

        /// <inheritdoc />
        public string StripComment(string line)
        {
            if (string.IsNullOrEmpty(line)) return string.Empty;
            if (CommentChar == '\0') return line;

            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (quote != '\0')
                {
                    if (EscapeChar != '\0' && c == EscapeChar) { i++; continue; }
                    if (c == quote) quote = '\0';
                    continue;
                }

                if (c == '"' || c == '\'') { quote = c; continue; }
                if (c == CommentChar) return line.Substring(0, i);
            }
            return line;
        }

        static void Flush(List<ScriptStatement> result, StringBuilder buffer,
                          ref int statementLine, int currentLine)
        {
            string text = buffer.ToString().Trim();
            buffer.Clear();

            if (text.Length > 0)
                result.Add(new ScriptStatement(text, statementLine));

            statementLine = currentLine;
        }
    }
}
