using System.Text;
using FToolkit.BetterConsole.Highlighting;
using FToolkit.BetterConsole.Terminal;

namespace FToolkit.BetterConsole.Editing;

public sealed class LineEditor
{
    public string Prompt { get; set; } = "> ";

    /// <summary>动态提示符。非空时优先于 Prompt，每次显示提示符时调用一次。</summary>
    public Func<string>? PromptProvider { get; set; }

    /// <summary>true 时每次重绘都重新取值（可用于异步状态显示），默认只在出现提示符时取一次。</summary>
    public bool LivePrompt { get; set; }

    public int MaxHistory { get; set; } = 200;
    public IHighlighter? Highlighter { get; set; }
    public Func<string, IEnumerable<string>>? CompletionSource { get; set; }

    readonly StringBuilder _text = new();
    readonly List<string> _history = new();
    int _cursor, _histIndex;
    string _draft = string.Empty;

    string _activePrompt = "> ";
    int _activePromptWidth;

    public string? ReadLine()
    {
        _text.Clear(); _cursor = 0; _histIndex = _history.Count; _draft = string.Empty;
        SnapshotPrompt();
        Render();

        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);

            if ((key.Modifiers & ConsoleModifiers.Control) != 0)
            {
                switch (key.Key)
                {
                    case ConsoleKey.C: Console.Write(Ansi.CR + Ansi.EraseToEol + Ansi.NewLine); return null;
                    case ConsoleKey.A: _cursor = 0; break;
                    case ConsoleKey.E: _cursor = _text.Length; break;
                    case ConsoleKey.K: _text.Length = _cursor; break;
                    case ConsoleKey.U: _text.Remove(0, _cursor); _cursor = 0; break;
                    case ConsoleKey.W: DeleteWordBack(); break;
                    case ConsoleKey.L: ConsoleScreen.Clear(); break;
                    default: continue;
                }
                Render();
                continue;
            }

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.Write(Ansi.NewLine);
                    return Accept();

                case ConsoleKey.Backspace:
                    if (_cursor > 0)
                    {
                        int prev = TextWidth.PrevIndex(_text.ToString(), _cursor);
                        _text.Remove(prev, _cursor - prev);
                        _cursor = prev;
                    }
                    break;

                case ConsoleKey.Delete:
                    if (_cursor < _text.Length)
                        _text.Remove(_cursor, TextWidth.NextIndex(_text.ToString(), _cursor) - _cursor);
                    break;

                case ConsoleKey.LeftArrow:
                    if (_cursor > 0) _cursor = TextWidth.PrevIndex(_text.ToString(), _cursor);
                    break;

                case ConsoleKey.RightArrow:
                    if (_cursor < _text.Length) _cursor = TextWidth.NextIndex(_text.ToString(), _cursor);
                    break;

                case ConsoleKey.Home: _cursor = 0; break;
                case ConsoleKey.End: _cursor = _text.Length; break;

                case ConsoleKey.UpArrow:
                    if (_histIndex > 0)
                    {
                        if (_histIndex == _history.Count) _draft = _text.ToString();
                        _histIndex--;
                        SetText(_history[_histIndex]);
                    }
                    break;

                case ConsoleKey.DownArrow:
                    if (_histIndex < _history.Count - 1)
                    {
                        _histIndex++;
                        SetText(_history[_histIndex]);
                    }
                    else if (_histIndex == _history.Count - 1)
                    {
                        _histIndex = _history.Count;
                        SetText(_draft);
                    }
                    break;

                case ConsoleKey.Tab:
                    Complete();
                    break;

                default:
                    if (char.IsControl(key.KeyChar)) continue;
                    _text.Insert(_cursor, key.KeyChar);
                    _cursor++;
                    break;
            }

            Render();
        }
    }

    string Accept()
    {
        string value = _text.ToString();
        if (value.Trim().Length > 0 && (_history.Count == 0 || _history[^1] != value))
        {
            _history.Add(value);
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
        }
        return value;
    }

    void Render()
    {
        if (LivePrompt) SnapshotPrompt();

        string line = _text.ToString();
        int budget = Math.Max(8, SafeWidth() - _activePromptWidth - 1);
        (int start, int end) = ComputeView(line, _cursor, budget);

        var sb = new StringBuilder(256);
        sb.Append(Ansi.CR).Append(Ansi.HideCursor).Append(_activePrompt);

        IReadOnlyList<Token> tokens = Highlighter?.Tokenize(line) ?? Array.Empty<Token>();
        foreach (Token token in tokens)
        {
            int s = Math.Max(token.Start, start);
            int e = Math.Min(token.End, end);
            if (e <= s) continue;
            sb.Append(Ansi.Sgr(token.Color, token.Bold));
            sb.Append(line, s, e - s);
        }

        sb.Append(Ansi.Reset).Append(Ansi.EraseToEol);

        int column = _activePromptWidth + TextWidth.Of(line, start, _cursor - start);
        sb.Append(Ansi.CursorTo(column + 1)).Append(Ansi.ShowCursor);

        Console.Write(sb.ToString());
    }

    void SnapshotPrompt()
    {
        string text;
        try { text = PromptProvider?.Invoke() ?? Prompt; }
        catch { text = Prompt; }              // 提供器抛异常时退回静态提示符

        _activePrompt = text ?? string.Empty;
        _activePromptWidth = TextWidth.OfVisible(_activePrompt);
    }


    static (int Start, int End) ComputeView(string line, int cursor, int budget)
    {
        if (TextWidth.Of(line) <= budget) return (0, line.Length);

        int start = 0;
        while (start < cursor && TextWidth.Of(line, start, cursor - start) > budget)
            start = TextWidth.NextIndex(line, start);

        int end = start, used = 0;
        while (end < line.Length)
        {
            int w = TextWidth.OfRuneAt(line, end);
            if (used + w > budget) break;
            used += w;
            end = TextWidth.NextIndex(line, end);
        }
        return (start, end);
    }

    static int SafeWidth()
    {
        try { return Math.Max(20, Console.WindowWidth); } catch { return 120; }
    }

    void SetText(string value)
    {
        _text.Clear(); _text.Append(value); _cursor = value.Length;
    }

    void DeleteWordBack()
    {
        string s = _text.ToString();
        int i = _cursor;
        while (i > 0 && char.IsWhiteSpace(s[i - 1])) i--;
        while (i > 0 && !char.IsWhiteSpace(s[i - 1])) i--;
        _text.Remove(i, _cursor - i);
        _cursor = i;
    }

    void Complete()
    {
        if (CompletionSource is null) return;

        int start = _cursor;
        while (start > 0 && !char.IsWhiteSpace(_text[start - 1])) start--;

        string prefix = _text.ToString(start, _cursor - start);
        if (prefix.Length == 0) return;

        string? common = null;
        int hits = 0;
        foreach (string candidate in CompletionSource(prefix))
        {
            hits++;
            common = common is null ? candidate : CommonPrefix(common, candidate);
        }

        if (common is null || common.Length <= prefix.Length) return;

        string insert = common.Substring(prefix.Length) + (hits == 1 ? " " : string.Empty);
        _text.Insert(_cursor, insert);
        _cursor += insert.Length;
    }

    static string CommonPrefix(string a, string b)
    {
        int n = Math.Min(a.Length, b.Length), i = 0;
        while (i < n && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) i++;
        return a.Substring(0, i);
    }
}
