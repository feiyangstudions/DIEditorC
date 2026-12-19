using System;
using System.Collections.Generic;
using System.Text;

namespace FToolkit.BetterConsole.Editing;

public static class CommandLineParser
{
    // ===================== 拆行（可配置转义） =====================
    // 约定：
    //   1. 传 null（或不传）→ 完全不处理转义，引号内外都按原始字符原样收下。
    //      这是 2.0 起的默认行为，需要旧行为请显式传 EscapingSettings.Legacy。
    //   2. 传 EscapingSettings → 引号外按 EscapeCharacter / Enabled 处理，
    //      引号内按 EscapeCharacterInString / EnabledInString 处理，
    //      命中 Rules 就替换，未命中按 Rules.Unmatched 决定（原样 / 删转义符 / 自定义）。

    /// <summary>拆行，<b>不处理任何转义</b>（引号内外均原样）。</summary>
    public static List<string> Split(string line) => Split(line, escaping: null, out _);

    /// <summary>拆行，同时带回每个参数是否被引号包裹（不处理任何转义）。</summary>
    public static List<string> Split(string line, out List<bool> quoted)
        => Split(line, escaping: null, out quoted);

    /// <summary>拆行，按 <paramref name="escaping"/> 处理转义；传 null 表示不处理转义。</summary>
    /// <param name="line">待拆分的命令行文本。</param>
    /// <param name="escaping">转义设置；null 或未启用时不处理转义。</param>
    public static List<string> Split(string line, EscapingSettings? escaping)
        => Split(line, escaping, out _);

    /// <summary>拆行，带回引号标记，并按 <paramref name="escaping"/> 处理转义。</summary>
    public static List<string> Split(string line, EscapingSettings? escaping, out List<bool> quoted)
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

            // ---- 1. 引号：整段收进当前参数，引号内的转义单独处理 ----
            if (c == '"' || c == '\'')
            {
                char quote = c;
                inToken = true;
                wasQuoted = true;
                i++;

                // 引号内使用的转义符（未启用时为 '\0'，即完全不处理）
                char esc = escaping?.InStringEscapeChar ?? '\0';
                EscapeSequenceRules? rules = escaping?.Rules;

                while (i < n)
                {
                    char q = Normalize(line[i]);

                    // ---- 引号内转义：命中的规则替换，未命中的按策略处理 ----
                    if (esc != '\0' && line[i] == esc && i + 1 < n)
                    {
                        char next = line[i + 1];
                        string seq = Resolve(rules, esc, next, inString: true);
                        buffer.Append(seq);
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

            // ---- 5. 引号外的转义 ----
            char outsideEsc = escaping?.OutsideEscapeChar ?? '\0';
            if (outsideEsc != '\0' && line[i] == outsideEsc && i + 1 < n)
            {
                char next = line[i + 1];
                // 未命中的序列默认原样保留，保证 D:\demo、正则 \d+ 这类输入不被吃掉
                buffer.Append(Resolve(escaping?.Rules, outsideEsc, next, inString: false));
                inToken = true;
                i += 2;
                continue;
            }

            // ---- 6. 普通字符：原样收下 ----
            buffer.Append(line[i]);
            inToken = true;
            i++;
        }

        if (inToken) Flush(parts, quoted, buffer, ref inToken, ref wasQuoted);
        return parts;
    }

    /// <summary>把一条转义序列交给规则表解析；规则表为空时按「原样保留」处理。</summary>
    static string Resolve(EscapeSequenceRules? rules, char escapeChar, char character, bool inString)
    {
        var context = new EscapeSequenceContext(escapeChar, character, inString);
        if (rules is null) return context.Literal;
        return rules.Resolve(context);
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
