using System;
using System.IO;
using System.Text;

namespace FToolkit.BetterConsole.Terminal;

/// <summary>
/// 输出开关：<see cref="Suppress"/> 期间所有写入 <see cref="Console.Out"/> 的内容被丢弃，
/// 用于脚本的 <c>RunEchoOutput = false</c>（只显示命令、不显示命令输出）。
/// <para>
/// 未处于抑制状态时完全不改变 <see cref="Console.Out"/>，平时零开销；
/// 支持嵌套（计数），任意一层要求抑制就抑制。
/// </para>
/// <para>
/// 边界：只拦截 <see cref="Console.Out"/>。命令若直接用 <c>Console.Error</c> 或自己缓存的
/// <c>TextWriter</c> 写日志，仍会显示。
/// </para>
/// </summary>
public static class ConsoleOutputGate
{
    static readonly object _sync = new();
    static int _depth;
    static TextWriter? _original;

    /// <summary>当前是否处于「丢弃输出」状态。</summary>
    public static bool IsSuppressed
    {
        get { lock (_sync) return _depth > 0; }
    }

    /// <summary>
    /// 进入「丢弃输出」状态，<c>Dispose</c> 时恢复。
    /// <code>
    /// using (ConsoleOutputGate.Suppress())
    /// {
    ///     // 这里的 Console.Write 都不会出现在屏幕上
    /// }
    /// </code>
    /// </summary>
    public static IDisposable Suppress()
    {
        lock (_sync)
        {
            if (_depth == 0)
            {
                _original = Console.Out;
                Console.SetOut(new GateWriter(_original));
            }
            _depth++;
        }
        return new Scope();
    }

    sealed class Scope : IDisposable
    {
        bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            lock (_sync)
            {
                if (_depth == 0) return;
                _depth--;
                if (_depth == 0 && _original is not null)
                {
                    Console.SetOut(_original);
                    _original = null;
                }
            }
        }
    }

    /// <summary>把写入全部丢掉的 TextWriter；Flush 仍转给原写器。</summary>
    sealed class GateWriter : TextWriter
    {
        readonly TextWriter _inner;

        public GateWriter(TextWriter inner) => _inner = inner;

        public override Encoding Encoding => _inner.Encoding;

        public override void Write(char value) { }
        public override void Write(string? value) { }
        public override void Write(char[] buffer, int index, int count) { }
        public override void WriteLine() { }
        public override void WriteLine(string? value) { }
        public override void Flush() => _inner.Flush();
    }
}
