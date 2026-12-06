using System.Collections.Generic;
using FToolkit.BetterConsole.Scripting;

namespace FToolkit.BetterConsole.Util
{
    /// <summary>
    /// 脚本解析器接口。宿主可以自己实现，替换 <see cref="DefaultScriptParser"/>。
    /// <para>
    /// 只需要回答一个问题：一段脚本文本，应该拆成哪几条待执行的命令行。
    /// 拆出来的每条 <see cref="ScriptStatement"/> 会原样交给
    /// <c>CommandLineParser.Split</c> 再切成参数，因此这里不必处理引号内的参数边界，
    /// 只要保证「不要把引号里的分隔符当成语句分隔符」即可。
    /// </para>
    /// </summary>
    public interface IScriptParser
    {
        /// <summary>把脚本文本拆成语句列表；空语句与纯注释行不会出现在结果里。</summary>
        IReadOnlyList<ScriptStatement> Parse(string script);

        /// <summary>只按换行切分（不切分号）。</summary>
        IReadOnlyList<ScriptStatement> ParseLines(string script);

        /// <summary>去掉一行里的注释部分（引号内的注释符保留）。</summary>
        string StripComment(string line);
    }
}
