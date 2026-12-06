using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ShellResourceKit
{
    /// <summary>
    /// 一个模块的「全量字符串表」：既能 ID → 文本，也能文本 → ID（这就是你要的那张表）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 单个模块的字符串表条目数通常在几千条量级，一次性建好索引后，
    /// 反查是内存字典查找，比反复 <see cref="StringResourceFinder.Find(string, MatchMode, double, int)"/> 快得多。
    /// </para>
    /// <code>
    /// var table = StringResourceTable.Build("shell32.dll", "zh-CN");
    /// foreach (var id in table.Lookup("用户")) Console.WriteLine(id);      // 21813
    /// table.SaveCsv("shell32.zh-CN.csv");
    /// </code>
    /// <para>
    /// <b>注意</b>：<c>Build("C:\Windows\System32\shell32.dll", "zh-CN")</c> 也能用（会自动在同目录
    /// 的 zh-CN 子目录里找 .mui），但主 DLL 本身没有字符串表，所以真正提供文本的是 .mui。
    /// <c>Count == 0</c> 时请看 <see cref="Diagnostics"/> 了解原因。
    /// </para>
    /// </remarks>
    public sealed class StringResourceTable
    {
        private readonly Dictionary<string, List<uint>> _reverse =
            new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);

        private StringResourceTable(IReadOnlyList<StringResource> resources, string module, ModuleResolution resolution)
        {
            Resources = resources;
            Module = module;
            Resolution = resolution;

            foreach (var resource in resources)
            {
                if (string.IsNullOrEmpty(resource.Text)) continue;

                List<uint> ids;
                if (!_reverse.TryGetValue(resource.Text, out ids))
                {
                    ids = new List<uint>();
                    _reverse[resource.Text] = ids;
                }

                if (!ids.Contains(resource.Id)) ids.Add(resource.Id);
            }

            foreach (var ids in _reverse.Values) ids.Sort();
        }

        /// <summary>按 ID 升序排列的全部条目。</summary>
        public IReadOnlyList<StringResource> Resources { get; private set; }

        /// <summary>模块名，例如 shell32.dll。</summary>
        public string Module { get; private set; }

        /// <summary>定位过程；查不到东西时看这里。</summary>
        public ModuleResolution Resolution { get; private set; }

        /// <summary>是否没有读到任何字符串（通常意味着没找到 .mui）。</summary>
        public bool IsEmpty
        {
            get { return Resources.Count == 0; }
        }

        /// <summary>为空时的诊断说明；非空返回 null。</summary>
        public string Diagnostics
        {
            get
            {
                if (!IsEmpty) return null;

                var builder = new StringBuilder();
                builder.Append("字符串表为空。");
                if (Resolution != null)
                {
                    if (Resolution.FileCount == 0)
                        builder.Append("原因：没有定位到任何文件。");
                    else
                        builder.Append("原因：找到了 ")
                               .Append(Resolution.FileCount)
                               .Append(" 个文件，但其中没有 RT_STRING 字符串表（主 DLL 在 Vista 之后通常不含字符串）。");

                    builder.AppendLine();
                    builder.Append(Resolution.ToText());
                }

                return builder.ToString();
            }
        }

        /// <summary>条目总数。</summary>
        public int Count
        {
            get { return Resources.Count; }
        }

        /// <summary>不同的文本条数（相同文本可能对应多个 ID）。</summary>
        public int DistinctTextCount
        {
            get { return _reverse.Count; }
        }

        // ------------------------------------------------------------------ 构建

        /// <summary>为某个模块建立全量字符串表。</summary>
        public static StringResourceTable Build(
            string module,
            string language = null,
            bool allLanguages = false,
            string systemDirectory = null)
        {
            var finder = new StringResourceFinder(systemDirectory);

            ModuleResolution resolution;
            var resources = finder.GetAll(module, language, allLanguages, out resolution);
            return new StringResourceTable(resources, ModuleLocator.NormalizeModuleName(module), resolution);
        }

        /// <summary>用已有查找器（带缓存）建立全量字符串表。</summary>
        public static StringResourceTable Build(
            StringResourceFinder finder,
            string module,
            string language = null,
            bool allLanguages = false)
        {
            if (finder == null) throw new ArgumentNullException(nameof(finder));

            ModuleResolution resolution;
            var resources = finder.GetAll(module, language, allLanguages, out resolution);
            return new StringResourceTable(resources, ModuleLocator.NormalizeModuleName(module), resolution);
        }

        // ------------------------------------------------------------------ 查询

        /// <summary>文本 → 全部相同文本的 ID（有序、去重）；没有返回空集合。</summary>
        public IReadOnlyList<uint> Lookup(string text)
        {
            if (text == null) return new uint[0];

            List<uint> ids;
            if (_reverse.TryGetValue(text.Trim(), out ids)) return ids.ToArray();
            return new uint[0];
        }

        /// <summary>尝试反查第一个 ID；没有返回 false，不会抛异常。</summary>
        public bool TryLookupFirst(string text, out uint id)
        {
            var ids = Lookup(text);
            if (ids.Count == 0)
            {
                id = 0;
                return false;
            }

            id = ids[0];
            return true;
        }

        /// <summary>尝试反查全部 ID；没有返回空集合（不是 null）。</summary>
        public bool TryLookup(string text, out IReadOnlyList<uint> ids)
        {
            ids = Lookup(text);
            return ids.Count > 0;
        }

        /// <summary>文本 → 第一个（最小的）ID；没有返回 null。</summary>
        /// <remarks>直接对返回值取 <c>.Value</c> 而它其实是 null 时会抛 <see cref="InvalidOperationException"/>，
        /// 不想处理就改用 <see cref="TryLookupFirst"/>。</remarks>
        public uint? LookupFirst(string text)
        {
            var ids = Lookup(text);
            return ids.Count == 0 ? (uint?)null : ids[0];
        }

        /// <summary>ID → 条目；没有返回 null。</summary>
        public StringResource Get(uint id)
        {
            foreach (var resource in Resources)
                if (resource.Id == id) return resource;

            return null;
        }

        /// <summary>
        /// 取一段连续 ID 的条目 —— 用来「看上下文」，
        /// 例如 21800 附近就是 发送传真 / 共享文档 / 「开始」菜单 …… 这一组系统文件夹名。
        /// </summary>
        public IReadOnlyList<StringResource> Range(uint fromId, uint toId)
        {
            if (toId < fromId) { uint t = fromId; fromId = toId; toId = t; }

            return Resources
                .Where(r => r.Id >= fromId && r.Id <= toId)
                .OrderBy(r => r.Id)
                .ToList();
        }

        /// <summary>列出所有「同一文本对应多个 ID」的条目，排查歧义用。</summary>
        public IReadOnlyList<KeyValuePair<string, IReadOnlyList<uint>>> Ambiguous()
        {
            return _reverse
                .Where(p => p.Value.Count > 1)
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new KeyValuePair<string, IReadOnlyList<uint>>(p.Key, p.Value.ToArray()))
                .ToList();
        }

        // ------------------------------------------------------------------ 导出

        public const string CsvHeader = "Id,Block,Slot,Text,Language,SourceFile";

        /// <summary>导出成 CSV 文本（UTF-8 BOM 写入时 Excel 可直接打开）。</summary>
        public string ToCsv(bool withHeader = true)
        {
            var sb = new StringBuilder();
            if (withHeader) sb.AppendLine(CsvHeader);

            foreach (var resource in Resources)
            {
                sb.Append(resource.Id.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(resource.BlockId.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(resource.Slot.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(EscapeCsv(resource.Text)).Append(',')
                  .Append(EscapeCsv(resource.Language)).Append(',')
                  .Append(EscapeCsv(resource.SourceFile))
                  .AppendLine();
            }

            return sb.ToString();
        }

        /// <summary>导出 CSV 到文件（带 BOM，中文不会乱码）。</summary>
        public void SaveCsv(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, ToCsv(), new UTF8Encoding(true));
        }

        /// <summary>导出成制表符分隔文本，方便直接粘进 Excel。</summary>
        public string ToTsv(bool withHeader = true)
        {
            var sb = new StringBuilder();
            if (withHeader) sb.AppendLine(CsvHeader.Replace(',', '\t'));

            foreach (var resource in Resources)
            {
                sb.Append(resource.Id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(resource.BlockId.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(resource.Slot.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(resource.Text.Replace('\t', ' ')).Append('\t')
                  .Append(resource.Language).Append('\t')
                  .Append(resource.SourceFile)
                  .AppendLine();
            }

            return sb.ToString();
        }

        private static string EscapeCsv(string value)
        {
            if (value == null) return string.Empty;

            bool needQuote = value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
            if (!needQuote) return value;

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
