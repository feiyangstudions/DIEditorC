using FToolkit.BetterConsole.Editing;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Highlighting;

public sealed class RuleBasedHighlighter : IHighlighter
{
    const string Specials = "|&;<>\"'#";

    readonly HighlightSchema _schema;

    public RuleBasedHighlighter(HighlightSchema schema)
        => _schema = schema ?? throw new ArgumentNullException(nameof(schema));

    Token Make(TokenKind kind, int start, int length)
        => new Token(kind, start, length, _schema.ColorOf(kind), _schema.BoldOf(kind));

    Token StyleWord(string line, int start, int length, bool firstWord,
                ref string? currentCommand, ref int argIndex)
    {
        string word = line.Substring(start, length);
        bool isOption = IsOption(word);
        bool optionAsParameter = _schema.HighlightOptions && isOption;

        // 1. 当前命令的位置参数表：最具体，优先级最高
        if (currentCommand is not null && _schema.TryGetArguments(currentCommand, out ArgumentHighlightSet set))
        {
            if (set.TryMatch(word, argIndex, out HighlightRule argRule))
            {
                if (!isOption) argIndex++;       // -v 这类开关不占位置
                return new Token(argRule.Kind, start, length, argRule.Color, argRule.Bold);
            }

            if (optionAsParameter)
                return Make(TokenKind.Parameter, start, length);

            if (set.AllowGlobalRules && _schema.TryMatch(word, out HighlightRule globalHit))
            {
                argIndex++;
                return new Token(globalHit.Kind, start, length, globalHit.Color, globalHit.Bold);
            }

            set.TryGetFallback(argIndex, out AnsiColor fallback, out bool fallbackBold);
            argIndex++;                          // ★ 未命中也要递增，第二个 name 才能落到位置 1
            return new Token(TokenKind.Plain, start, length, fallback, fallbackBold);
        }

        // 2. 全局规则表
        if (_schema.TryMatch(word, out HighlightRule rule))
        {
            if (firstWord) currentCommand = _schema.ResolveCommand(word);
            else if (!isOption) argIndex++;
            return new Token(rule.Kind, start, length, rule.Color, rule.Bold);
        }

        // 3. 短横线开关
        if (optionAsParameter)
            return Make(TokenKind.Parameter, start, length);

        // 4. 数字
        if (IsNumber(word))
        {
            if (!firstWord) argIndex++;
            return Make(TokenKind.Number, start, length);
        }

        // 5. 首词当命令名
        if (firstWord)
        {
            currentCommand = _schema.ResolveCommand(word);
            return Make(TokenKind.Command, start, length);
        }

        argIndex++;
        return new Token(TokenKind.Plain, start, length, AnsiColor.Default);
    }


    public static bool IsOption(string word)
    {
        if (word.Length < 2 || word[0] != '-') return false;
        if (word[1] == '-') return word.Length > 2 && IsAsciiLetter(word[2]);
        return IsAsciiLetter(word[1]);
    }

    static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    static bool IsNumber(string word)
    {
        int i = word.Length > 0 && (word[0] == '-' || word[0] == '+') ? 1 : 0;
        if (i >= word.Length) return false;

        bool hasDigit = false, hasDot = false;
        for (; i < word.Length; i++)
        {
            char c = word[i];
            if (c >= '0' && c <= '9') { hasDigit = true; continue; }
            if (c == '.' && !hasDot) { hasDot = true; continue; }
            return false;
        }
        return hasDigit;
    }

    // ================= 条件高亮用的中间信息 =================

    /// <summary>一个词在命令行里的位置信息，供条件高亮构造上下文。</summary>
    struct WordSlot
    {
        public int TokenIndex;      // 在 tokens 列表里的下标
        public string Word;         // 词本身
        public int Position;        // 位置参数序号（0 起）；命令名为 -1
        public bool IsCommand;
        public string? Command;     // 归一化后的命令名
        public string? RawCommand;  // 实际输入的命令名（可能是别名）
        public int Segment;         // 属于第几段命令（; | & 分段）
    }

    public IReadOnlyList<Token> Tokenize(string line)
    {
        var tokens = new List<Token>();
        if (string.IsNullOrEmpty(line)) return tokens;

        // 每段命令的参数列表，段号与 WordSlot.Segment 对应
        var segments = new List<List<string>> { new() };
        var slots = new List<WordSlot>();

        int i = 0, n = line.Length;
        bool firstWord = true;
        string? currentCommand = null;
        int argIndex = 0;                        // ★ 当前命令的位置参数序号

        while (i < n)
        {
            char c = CommandLineParser.Normalize(line[i]);

            if (char.IsWhiteSpace(c))
            {
                int ws = i;
                while (i < n && char.IsWhiteSpace(line[i])) i++;
                tokens.Add(new Token(TokenKind.Plain, ws, i - ws, AnsiColor.Default));
                continue;
            }

            if (c == '#')
            {
                tokens.Add(Make(TokenKind.Comment, i, n - i));
                break;
            }

            if (c == '"' || c == '\'')
            {
                int start = i++;
                bool closed = false;
                while (i < n)
                {
                    if (c == '"' && line[i] == '\\' && i + 1 < n) { i += 2; continue; }
                    if (CommandLineParser.Normalize(line[i]) == c) { i++; closed = true; break; }
                    i++;
                }
                tokens.Add(Make(closed ? TokenKind.String : TokenKind.Error, start, i - start));

                int pos = argIndex;
                AddArgument(segments, ArgText(line, start, i - start));
                slots.Add(new WordSlot
                {
                    TokenIndex = tokens.Count - 1,
                    Word = line.Substring(start, i - start),
                    Position = firstWord ? -1 : pos,
                    IsCommand = firstWord,
                    Command = currentCommand,
                    RawCommand = null,
                    Segment = segments.Count - 1,
                });

                if (!firstWord) argIndex++;      // ★ 字符串占一个位置
                firstWord = false;
                continue;
            }

            if (c == '$')
            {
                int start = i++;
                while (i < n && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                tokens.Add(Make(i - start > 1 ? TokenKind.Variable : TokenKind.Error, start, i - start));

                int pos = argIndex;
                AddArgument(segments, line.Substring(start, i - start));
                slots.Add(new WordSlot
                {
                    TokenIndex = tokens.Count - 1,
                    Word = line.Substring(start, i - start),
                    Position = firstWord ? -1 : pos,
                    IsCommand = firstWord,
                    Command = currentCommand,
                    RawCommand = null,
                    Segment = segments.Count - 1,
                });

                if (!firstWord) argIndex++;
                firstWord = false;
                continue;
            }

            if (c is '|' or '&' or ';')
            {
                int start = i++;
                if (i < n && line[i] == c) i++;
                else if (c == '|' && i < n && line[i] == '&') i++;

                tokens.Add(Make(TokenKind.Operator, start, i - start));
                firstWord = true;
                currentCommand = null;
                argIndex = 0;                    // ★ 新命令，位置重算
                segments.Add(new List<string>()); // ★ 新的一段
                continue;
            }

            if (c is '>' or '<')
            {
                int start = i++;
                if (i < n && line[i] == '>') i++;
                tokens.Add(Make(TokenKind.Redirect, start, i - start));
                continue;                        // 重定向目标不占位置
            }

            int wordStart = i;
            while (i < n && !char.IsWhiteSpace(line[i]) && Specials.IndexOf(line[i]) < 0) i++;
            if (i == wordStart) i++;

            bool isFirst = firstWord;
            int position = argIndex;
            int segment = segments.Count - 1;

            tokens.Add(StyleWord(line, wordStart, i - wordStart, firstWord,
                                 ref currentCommand, ref argIndex));

            string word = line.Substring(wordStart, i - wordStart);
            slots.Add(new WordSlot
            {
                TokenIndex = tokens.Count - 1,
                Word = word,
                Position = isFirst ? -1 : position,
                IsCommand = isFirst,
                Command = currentCommand,
                RawCommand = isFirst ? word : null,
                Segment = segment,
            });

            if (!isFirst && !IsOption(word))
                AddArgument(segments, word);

            firstWord = false;
        }

        // ★ 第二遍：条件高亮优先级最高，命中就覆盖第一遍的颜色。
        ApplyConditional(tokens, slots, segments, line);
        return tokens;
    }

    /// <summary>把条件高亮规则套到已经分词的结果上。</summary>
    void ApplyConditional(List<Token> tokens, List<WordSlot> slots,
                          List<List<string>> segments, string line)
    {
        if (_schema.ConditionalRules.Count == 0 || slots.Count == 0) return;

        foreach (WordSlot slot in slots)
        {
            IReadOnlyList<string> arguments = slot.Segment >= 0 && slot.Segment < segments.Count
                ? segments[slot.Segment]
                : (IReadOnlyList<string>)Array.Empty<string>();

            // 上一个参数：只认位置参数；第一个参数没有上一个参数
            string previousArgument = slot.Position > 0 && slot.Position - 1 < arguments.Count
                ? arguments[slot.Position - 1]
                : string.Empty;

            string? nextArgument = slot.Position >= 0 && slot.Position + 1 < arguments.Count
                ? arguments[slot.Position + 1]
                : null;

            var context = new HighlightContext(
                line, slot.Word, slot.IsCommand, slot.Position,
                slot.Command, slot.RawCommand, arguments, previousArgument, nextArgument);

            if (!_schema.TryMatchConditional(context, out AnsiColor color, out bool bold)) continue;

            Token old = tokens[slot.TokenIndex];
            tokens[slot.TokenIndex] = new Token(TokenKind.Highlight, old.Start, old.Length, color, bold);
        }
    }

    static void AddArgument(List<List<string>> segments, string value)
    {
        if (segments.Count == 0) segments.Add(new List<string>());
        segments[^1].Add(value);
    }

    /// <summary>引号内的内容按去掉引号后的值参与参数比较，方便写 PreviousArgument == "filename"。</summary>
    static string ArgText(string line, int start, int length)
    {
        if (length >= 2)
        {
            char first = CommandLineParser.Normalize(line[start]);
            char last = CommandLineParser.Normalize(line[start + length - 1]);
            if ((first == '"' || first == '\'') && first == last)
                return line.Substring(start + 1, length - 2);
        }
        return line.Substring(start, length);
    }
}
