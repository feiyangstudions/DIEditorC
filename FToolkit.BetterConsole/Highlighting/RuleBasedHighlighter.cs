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
    public IReadOnlyList<Token> Tokenize(string line)
    {
        var tokens = new List<Token>();
        if (string.IsNullOrEmpty(line)) return tokens;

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
                if (!firstWord) argIndex++;      // ★ 字符串占一个位置
                firstWord = false;
                continue;
            }

            if (c == '$')
            {
                int start = i++;
                while (i < n && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                tokens.Add(Make(i - start > 1 ? TokenKind.Variable : TokenKind.Error, start, i - start));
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

            tokens.Add(StyleWord(line, wordStart, i - wordStart, firstWord,
                                 ref currentCommand, ref argIndex));
            firstWord = false;
        }

        return tokens;
    }
}
