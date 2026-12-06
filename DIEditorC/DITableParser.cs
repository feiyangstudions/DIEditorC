using DIEditor.Core;
using FToolkit.BetterConsole.Terminal;
using System.Text;
using System.Text.RegularExpressions;

namespace DIEditorC
{
    internal static class DITableParser
    {
        public static string Parse(IDIContent content)
        {
            StringBuilder sb = new StringBuilder();
            string emptyStr = $"{Ansi.Sgr(AnsiColor.BrightBlack)}(空){Ansi.Reset}";

            sb.AppendLine($"{Ansi.Sgr(AnsiColor.Green)}自定义路径名称: {Ansi.Reset}{(content.HasCustomName ? content.CustomName : emptyStr)}");
            // 解析资源引用
            if (content.HasCustomName)
            {
                Regex regex = new Regex(@"^@(?<path>(?:%[^%]+%|[A-Za-z]:\\\\)[^\r\n,<>|]*|[^,\r\n]+),-(?<index>\d+)$");
                if (regex.Match(content.CustomName).Success)
                {
                    var parseres = DLLResourceParser.ParseResource(content.CustomName);
                    sb.AppendLine(Ansi.Sgr(AnsiColor.BrightBlack) + "   [资源引用] 转换结果: " + Ansi.Sgr(AnsiColor.BrightBlue) + parseres + Ansi.Reset);
                }
            }
            sb.AppendLine($"{Ansi.Sgr(AnsiColor.Green)}自定义图标路径: {Ansi.Reset}{(content.HasCustomIcon ? content.CustomIconPath : emptyStr)}");
            sb.AppendLine($"{Ansi.Sgr(AnsiColor.Green)}自定义图标索引: {Ansi.Reset}{(content.HasCustomIcon ? content.CustomIconIndex.ToString() : emptyStr)}");
            sb.AppendLine($"{Ansi.Sgr(AnsiColor.Green)}自定义悬停提示: {Ansi.Reset}{(content.HasCustomTooltip ? content.CustomTooltip : emptyStr)}");
            sb.AppendLine($"{Ansi.Sgr(AnsiColor.Green)}自定义文件名称: {Ansi.Reset}{(content.CustomFileName.Count != 0 ? "" : emptyStr)}"); // 有内容就不写，为下一行遍历输出做准备
            if (content.CustomFileName.Count != 0)
                foreach (var file in content.CustomFileName) // 遍历输出文件名
                    sb.AppendLine($"    {Ansi.Sgr(AnsiColor.Cyan)}{file.Key} => {Ansi.Reset}{file.Value}");

            return sb.ToString();
        }
    }
}
