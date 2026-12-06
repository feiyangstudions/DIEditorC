using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ShellResourceKit
{
    /// <summary>
    /// 直接处理 desktop.ini 这类「间接字符串」配置文件：读出 LocalizedResourceName 并解析成人话。
    /// </summary>
    /// <remarks>
    /// <para>
    /// desktop.ini 是 INI 文本，编码通常是 UTF-16LE（带 BOM），少数是 ANSI/UTF-8，这里都做了探测。
    /// </para>
    /// <code>
    /// var ini = DesktopIniFile.Load(@"C:\Users\desktop.ini");
    /// Console.WriteLine(ini.ResolveLocalizedResourceName());   // 用户
    /// </code>
    /// </remarks>
    public static class DesktopIniHelper
    {
        /// <summary>读取 INI 里的一个键值；找不到返回 null。</summary>
        public static string GetValue(string iniPath, string section, string key)
        {
            var values = ReadSection(iniPath, section);
            string value;
            return values.TryGetValue(key, out value) ? value : null;
        }

        /// <summary>读取整个小节（键名大小写不敏感）。</summary>
        public static IDictionary<string, string> ReadSection(string iniPath, string section)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(iniPath)) return result;

            string currentSection = null;

            foreach (var rawLine in ReadAllLinesSmart(iniPath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                if (line[0] == ';' || line[0] == '#') continue;

                if (line[0] == '[')
                {
                    int close = line.IndexOf(']');
                    currentSection = close > 1 ? line.Substring(1, close - 1).Trim() : null;
                    continue;
                }

                if (currentSection == null) continue;
                if (!string.Equals(currentSection, section, StringComparison.OrdinalIgnoreCase)) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string name = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();

                // 去掉成对引号
                if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                    value = value.Substring(1, value.Length - 2);

                result[name] = value;
            }

            return result;
        }

        /// <summary>
        /// 读 desktop.ini 的 LocalizedResourceName 并解析成实际显示的文本；失败返回 null。
        /// </summary>
        public static string ResolveLocalizedResourceName(
            string iniPath,
            StringResourceFinder finder = null,
            string language = null)
        {
            string value = GetValue(iniPath, ".ShellClassInfo", "LocalizedResourceName");
            if (string.IsNullOrEmpty(value)) return null;

            return ResolveIndirectString(value, finder, language);
        }

        /// <summary>解析一个间接字符串（<c>@路径,-ID</c> 形式），失败返回 null。</summary>
        public static string ResolveIndirectString(
            string indirectString,
            StringResourceFinder finder = null,
            string language = null)
        {
            IndirectString parsed;
            if (!IndirectString.TryParse(indirectString, out parsed)) return null;

            // 先从字符串里自带的模块路径解析（可能是 %SystemRoot% 或绝对路径）
            if (finder == null) finder = new StringResourceFinder();

            string original = finder.SystemDirectory;

            try
            {
                string directory = Path.GetDirectoryName(parsed.ExpandedModulePath);
                if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
                    finder.SystemDirectory = directory;

                string text = finder.GetText(parsed.ModuleFileName, parsed.StringId, language);
                if (text != null) return text;
            }
            finally
            {
                finder.SystemDirectory = original;
            }

            // 回退：按模块名在本机 System32 里找
            return finder.GetText(parsed.ModuleFileName, parsed.StringId, language);
        }

        /// <summary>
        /// 生成写回 desktop.ini 用的一行。注意模块必须写主模块 shell32.dll，
        /// 不能写 .mui —— 字符串虽然存在 .mui 里，但间接字符串指向的是逻辑模块。
        /// </summary>
        /// <remarks>
        /// 只给文件名（如 <c>shell32.dll</c>）时，自动补成
        /// <c>@%SystemRoot%\system32\shell32.dll,-21829</c> 这种通用写法。
        /// </remarks>
        public static string BuildLocalizedResourceName(string module, uint resourceId)
        {
            string path = BuildModulePath(module);
            return IndirectString.ForResourceId(path, resourceId).ToString();
        }

        /// <summary>把模块名补成 <c>%SystemRoot%\system32\xxx.dll</c> 形式的完整路径。</summary>
        public static string BuildModulePath(string module)
        {
            if (string.IsNullOrWhiteSpace(module)) throw new ArgumentException("模块名不能为空。", nameof(module));

            string text = module.Trim();

            // 已经是完整路径 / 已带变量，原样保留
            if (text.IndexOf('\\') >= 0 || text.IndexOf('/') >= 0 || text.IndexOf('%') >= 0)
                return text;

            return @"%SystemRoot%\system32\" + ModuleLocator.NormalizeModuleName(text);
        }

        // ------------------------------------------------------------------ 内部

        private static IEnumerable<string> ReadAllLinesSmart(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Encoding encoding = DetectEncoding(bytes, out int skip);

            string text = encoding.GetString(bytes, skip, bytes.Length - skip);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);

            return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static Encoding DetectEncoding(byte[] bytes, out int skip)
        {
            skip = 0;

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                skip = 2;
                return Encoding.Unicode;
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                skip = 2;
                return Encoding.BigEndianUnicode;
            }

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                skip = 3;
                return new UTF8Encoding(false);
            }

            // 没有 BOM：偶数长度且隔字节为 0 就当成 UTF-16LE
            bool looksUtf16 = bytes.Length >= 4 && bytes.Length % 2 == 0;
            if (looksUtf16)
            {
                for (int i = 1; i < Math.Min(bytes.Length, 64); i += 2)
                {
                    if (bytes[i] != 0) { looksUtf16 = false; break; }
                }
            }

            return looksUtf16 ? Encoding.Unicode : Encoding.Default;
        }
    }
}
