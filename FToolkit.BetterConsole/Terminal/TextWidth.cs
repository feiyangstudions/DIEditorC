using System.Text;

namespace FToolkit.BetterConsole.Terminal;

/// <summary>终端显示宽度：汉字占 2 列，用 string.Length 算光标必错。</summary>
public static class TextWidth
{
    public static int Of(string s, int start = 0, int count = -1)
    {
        if (count < 0) count = s.Length - start;
        int end = start + count, width = 0;

        while (start < end)
        {
            if (!Rune.TryGetRuneAt(s, start, out Rune rune)) { width++; start++; continue; }
            width += Of(rune);
            start += rune.Utf16SequenceLength;
        }
        return width;
    }

    public static int OfRuneAt(string s, int index)
        => Rune.TryGetRuneAt(s, index, out Rune rune) ? Of(rune) : 1;

    public static int NextIndex(string s, int index)
        => Rune.TryGetRuneAt(s, index, out Rune rune) ? index + rune.Utf16SequenceLength : index + 1;

    public static int PrevIndex(string s, int index)
    {
        int i = index > 0 ? index - 1 : 0;
        while (i > 0 && char.IsLowSurrogate(s[i])) i--;
        return i;
    }

    public static string Pad(string text, int width)
    {
        int used = Of(text);
        return used >= width ? text : text + new string(' ', width - used);
    }

    static int Of(Rune rune)
    {
        int v = rune.Value;
        if (v < 0x20 || (v >= 0x7F && v < 0xA0)) return 0;
        if (v >= 0x0300 && v <= 0x036F) return 0;

        if (v >= 0x1100 && (
             v <= 0x115F ||
            (v >= 0x2E80 && v <= 0xA4CF && v != 0x303F) ||
            (v >= 0xAC00 && v <= 0xD7A3) ||
            (v >= 0xF900 && v <= 0xFAFF) ||
            (v >= 0xFE30 && v <= 0xFE6F) ||
            (v >= 0xFF00 && v <= 0xFF60) ||
            (v >= 0xFFE0 && v <= 0xFFE6) ||
            (v >= 0x1F300 && v <= 0x1F64F) ||
            (v >= 0x1F900 && v <= 0x1F9FF) ||
            (v >= 0x20000 && v <= 0x3FFFD))) return 2;

        return 1;
    }
    /// <summary>
    /// 提示符这类「可含 ANSI 颜色」的文本的显示宽度：
    /// 跳过 CSI/OSC 序列，只算最后一行的可见字符。
    /// </summary>
    public static int OfVisible(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;

        int lastBreak = s.LastIndexOfAny(Breaks);
        if (lastBreak >= 0) s = s.Substring(lastBreak + 1);

        int width = 0;
        for (int i = 0; i < s.Length;)
        {
            if (s[i] == '\u001b') { i = SkipAnsi(s, i); continue; }
            if (!Rune.TryGetRuneAt(s, i, out Rune rune)) { i++; continue; }
            width += Of(rune);
            i += rune.Utf16SequenceLength;
        }
        return width;
    }

    static readonly char[] Breaks = { '\n', '\r' };

    static int SkipAnsi(string s, int i)
    {
        if (i + 1 >= s.Length) return i + 1;
        char next = s[i + 1];

        if (next == '[')                                   // CSI
        {
            int j = i + 2;
            while (j < s.Length && s[j] >= 0x30 && s[j] <= 0x3F) j++;   // 参数
            while (j < s.Length && s[j] >= 0x20 && s[j] <= 0x2F) j++;   // 中间
            if (j < s.Length && s[j] >= 0x40 && s[j] <= 0x7E) j++;      // 终止
            return j;
        }

        if (next == ']')                                   // OSC：ESC ] ... BEL 或 ESC \
        {
            int j = i + 2;
            while (j < s.Length)
            {
                if (s[j] == '\a') return j + 1;
                if (s[j] == '\u001b' && j + 1 < s.Length && s[j + 1] == '\\') return j + 2;
                j++;
            }
            return s.Length;
        }

        return i + 2;
    }

}
