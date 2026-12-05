using System.Collections.Generic;

namespace FToolkit.BetterConsole.Highlighting;

/// <summary>高亮扩展点：实现它就能完全接管分词。</summary>
public interface IHighlighter
{
    IReadOnlyList<Token> Tokenize(string line);
}
