using System;
using System.Collections.Generic;
using System.Text;

namespace FToolkit.BetterConsole.Editing;

public static class CommandLineParser
{
    /// <summary>拆行。支持半角/全角引号、引号内空格、双引号内 \" \\ \n \t \r 转义。</summary>
    public static List<string> Split(string line) => Split(line, out _);

    /// <summary>拆行，同时带回每个参数是否被引号包裹。</summary>
    public static List<string> Split(string line, out List<bool> quoted)
    {
        var parts = new List<string>();
        quoted = new List<bool>();
        if (string.IsNullOrEmpty(line)) return parts;

        var buffer = new StringBuilder();
        bool inToken = false;      // 区分「空参数」和「没有参数」
        bool wasQuoted = false;

        int i = 0, n = line.Length;

        while (i < n)
        {
            char c = Normalize(line[i]);

            // ---- 1. 引号：整段原样收进当前参数 ----
            if (c == '"' || c == '\'')
            {
                char quote = c;
                inToken = true;
                wasQuoted = true;
                i++;

                while (i < n)
                {
                    char q = Normalize(line[i]);

                    // 双引号内允许转义；单引号内一律原样
                    if (quote == '"' && line[i] == '\\' && i + 1 < n)
                    {
                        char next = line[i + 1];
                        buffer.Append(next switch
                        {
                            'n' => '\n',
                            't' => '\t',
                            'r' => '\r',
                            '"' => '"',
                            '\\' => '\\',
                            _ => '\\',    // 未知转义原样保留反斜杠
                        });

                        i += 2;
                        continue;
                    }

                    if (q == quote) { i++; break; }   // 闭合
                    buffer.Append(line[i]);
                    i++;
                }
                continue;                 // 引号内不参与任何分隔判断
            }

            // ---- 2. 注释：引号外遇到 # 整行结束（值里要有 # 就加引号） ----
            if (c == '#') break;

            // ---- 3. 空白：结束当前参数 ----
            if (char.IsWhiteSpace(c))
            {
                if (inToken) Flush(parts, quoted, buffer, ref inToken, ref wasQuoted);
                i++;
                continue;
            }

            // ---- 4. 运算符：独立成参数 ----
            if (c is '|' or '&' or ';' or '>' or '<')
            {
                if (inToken) Flush(parts, quoted, buffer, ref inToken, ref wasQuoted);

                var op = new StringBuilder().Append(c);
                i++;
                if (i < n)
                {
                    char nb = Normalize(line[i]);
                    if (nb == c || (c == '|' && nb == '&') || (c == '>' && nb == '&'))
                    {
                        op.Append(nb);
                        i++;
                    }
                }
                parts.Add(op.ToString());
                quoted.Add(false);
                continue;
            }

            // ---- 5. 普通字符：引号外不做转义，\' 一律原样 ----
            // Windows 路径（D:\demo）与正则（\d+）都依赖反斜杠原样保留，
            // 转义只在双引号内部生效，见上面的引号分支。

            buffer.Append(line[i]);
            inToken = true;
            i++;
        }

        if (inToken) Flush(parts, quoted, buffer, ref inToken, ref wasQuoted);
        return parts;
    }

    static void Flush(List<string> parts, List<bool> quoted,
                      StringBuilder buffer, ref bool inToken, ref bool wasQuoted)
    {
        parts.Add(buffer.ToString());
        quoted.Add(wasQuoted);
        buffer.Clear();
        inToken = false;
        wasQuoted = false;
    }

    /// <summary>把中文输入法打出的全角引号折算成半角，字符数不变，索引可直接对齐。</summary>
    public static char Normalize(char c) => c switch
    {
        '\u201C' or '\u201D' or '\u300C' or '\u300D' => '"',   // “ ” 「 」
        '\u2018' or '\u2019' => '\'',                          // ‘ ’
        _ => c,
    };

    /// <summary>调试用：每个参数用方括号包起来，一眼看出空格与空参数。</summary>
    public static string Describe(IEnumerable<string> args)
    {
        var sb = new StringBuilder();
        int count = 0;
        foreach (string arg in args)
        {
            if (count++ > 0) sb.Append(' ');
            sb.Append('[').Append(arg).Append(']');
        }
        return count == 0 ? "(无参数)" : sb.ToString();
    }
}
