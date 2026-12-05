using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FToolkit.BetterConsole.Terminal;

/// <summary>Windows 控制台的虚拟终端开关。</summary>
public static class Vt
{
    public static bool Enabled { get; private set; }

    const int StdOutputHandle = -11;
    const uint EnableVt = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr GetStdHandle(int nStdHandle);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

    public static bool Enable()
    {
        if (Enabled) return true;
        if (!OperatingSystem.IsWindows()) { Enabled = true; return true; }

        try
        {
            IntPtr handle = GetStdHandle(StdOutputHandle);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return false;
            if (!GetConsoleMode(handle, out uint mode)) return false;

            // 只开 VT 解析，不要 DisableNewlineAutoReturn：
            // 那个标志会让 \n 只换行不回车，导致后续输出从输入末尾所在列开始。
            Enabled = SetConsoleMode(handle, mode | EnableVt);
        }
        catch { Enabled = false; }

        return Enabled;
    }
}

/// <summary>屏幕级操作。</summary>
public static class ConsoleScreen
{
    /// <summary>
    /// 真正清屏：擦可视区 + 擦滚动缓冲区 + 光标归位。
    /// 不走 Console.Clear()，因为它只擦可视区、滚动条往上仍能看到历史，
    /// 而且会重置 conhost 内部缓冲状态，和行编辑器的绝对列定位互相打架。
    /// </summary>
    public static void Clear(bool clearScrollback = true)
    {
        if (Vt.Enabled)
        {
            var sb = new StringBuilder(Ansi.EraseScreen);
            if (clearScrollback) sb.Append(Ansi.EraseScrollback);
            sb.Append(Ansi.CursorHome);

            Console.Out.Write(sb.ToString());
            Console.Out.Flush();
            return;
        }

        try { Console.Clear(); } catch { /* 输出重定向时忽略 */ }
    }
}
