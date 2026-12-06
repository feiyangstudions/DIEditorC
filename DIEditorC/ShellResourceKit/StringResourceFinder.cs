using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ShellResourceKit
{
    /// <summary>
    /// 字符串资源查找器：给定文本反查资源 ID，或给定 ID 正向取文本。
    /// </summary>
    /// <remarks>
    /// <para>
    /// Windows 没有「文本 → 资源 ID」的 API，只能枚举字符串表逐条比对，
    /// 本类就是把这件事做好：自动定位 MUI、跨文件去重、多种匹配方式、模糊匹配。
    /// </para>
    /// <para>
    /// 典型用法：
    /// <code>
    /// var finder = new StringResourceFinder();
    /// var result = finder.Find("用户", MatchMode.Exact);
    /// Console.WriteLine(result.First.IndirectString);   // @%SystemRoot%\system32\shell32.dll,-21829
    /// </code>
    /// </para>
    /// </remarks>
    public sealed class StringResourceFinder
    {
        private readonly Dictionary<string, IReadOnlyList<StringResource>> _cache =
            new Dictionary<string, IReadOnlyList<StringResource>>(StringComparer.OrdinalIgnoreCase);

        private readonly object _cacheLock = new object();

        /// <summary>
        /// 当作 System32 使用的目录。为 null 时自动探测本机 System32；
        /// 分析其它系统的文件时，把它设成拷出来的目录即可。
        /// </summary>
        public string SystemDirectory { get; set; }

        /// <summary>
        /// 生成 <see cref="ResourceMatch.IndirectString"/> 时使用的模块前缀，默认 null 表示
        /// 按 <see cref="SystemDirectory"/> 自动判断。<br/>
        /// 想固定输出写回 desktop.ini 用的形式，就设为 <c>@"%SystemRoot%\system32\"</c>。
        /// </summary>
        public string ModuleReferenceRoot { get; set; }

        /// <summary>是否复用已解析的字符串表（默认开启）。</summary>
        public bool UseCache { get; set; } = true;

        /// <summary>解析某个文件失败时的回调；不设置则静默跳过该文件。</summary>
        public Action<string, Exception> OnFileError { get; set; }

        public StringResourceFinder()
        {
        }

        public StringResourceFinder(string systemDirectory)
        {
            SystemDirectory = systemDirectory;
        }

        // ------------------------------------------------------------------ 反查：文本 → ID

        /// <summary>在默认模块（shell32.dll）中查找文本。</summary>
        public ResourceSearchResult Find(string text)
        {
            return Find(text, MatchMode.Contains);
        }

        /// <summary>在默认模块（shell32.dll）中查找文本。</summary>
        public ResourceSearchResult Find(string text, MatchMode mode, double threshold = 0.55, int limit = 50)
        {
            return Find(text, "shell32.dll", mode, threshold, limit);
        }

        /// <summary>在指定模块中查找文本。</summary>
        public ResourceSearchResult Find(
            string text,
            string module,
            MatchMode mode = MatchMode.Contains,
            double threshold = 0.55,
            int limit = 50,
            string language = null,
            bool allLanguages = false)
        {
            var query = new ResourceQuery(text)
            {
                Mode = mode,
                Threshold = threshold,
                Limit = limit,
                SortByScore = mode == MatchMode.Fuzzy
            };

            return Search(module, query, language, allLanguages);
        }

        /// <summary>按查询对象执行查找。</summary>
        public ResourceSearchResult Search(
            string module,
            ResourceQuery query,
            string language = null,
            bool allLanguages = false)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (query.Text == null && query.Mode != MatchMode.Regex)
                throw new ArgumentException("查询文本不能为空。", nameof(query));

            if (query.Mode == MatchMode.Regex)
                new Regex(query.Text ?? string.Empty);   // 提前暴露非法正则

            var resolution = ModuleLocator.ResolveDetailed(module, SystemDirectory, language, allLanguages);
            var files = resolution.Files;
            string moduleReference = BuildModuleReference(module);

            var matches = new List<ResourceMatch>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int scanned = 0;

            foreach (var file in files)
            {
                IReadOnlyList<StringResource> resources;
                try
                {
                    resources = LoadResources(file);
                }
                catch (Exception ex)
                {
                    OnFileError?.Invoke(file.Path, ex);
                    continue;
                }

                scanned += resources.Count;

                foreach (var resource in resources)
                {
                    // 同一 (ID, 文本) 在 .mui 与主模块中重复时只保留先读到的（优先当前语言）
                    string key = resource.Id.ToString(CultureInfo.InvariantCulture) + "\u0001" + resource.Text;
                    if (!seen.Add(key)) continue;

                    if (resource.Text.Length == 0 && !query.IncludeEmpty) continue;

                    double score;
                    if (!IsMatch(query, resource.Text, out score)) continue;

                    matches.Add(new ResourceMatch
                    {
                        Id = resource.Id,
                        Text = resource.Text,
                        Score = score,
                        ModuleReference = moduleReference,
                        SourceFile = file.Path,
                        Language = file.Language
                    });
                }
            }

            if (query.SortByScore || query.Mode == MatchMode.Fuzzy)
            {
                matches.Sort((a, b) =>
                {
                    int byScore = b.Score.CompareTo(a.Score);
                    return byScore != 0 ? byScore : a.Id.CompareTo(b.Id);
                });
            }
            else
            {
                matches.Sort((a, b) => a.Id.CompareTo(b.Id));
            }

            int totalMatches = matches.Count;
            if (query.Limit > 0 && matches.Count > query.Limit)
                matches.RemoveRange(query.Limit, matches.Count - query.Limit);

            return new ResourceSearchResult
            {
                Matches = matches,
                TotalMatchCount = totalMatches,
                ScannedCount = scanned,
                Files = files,
                Query = query,
                Resolution = resolution
            };
        }

        /// <summary>
        /// 在多个模块中一起查找，结果按模块分组。
        /// </summary>
        public IReadOnlyDictionary<string, ResourceSearchResult> FindInModules(
            string text,
            IEnumerable<string> modules,
            MatchMode mode = MatchMode.Contains,
            double threshold = 0.55,
            int limitPerModule = 20)
        {
            if (modules == null) throw new ArgumentNullException(nameof(modules));

            var results = new Dictionary<string, ResourceSearchResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var module in modules)
            {
                if (string.IsNullOrWhiteSpace(module)) continue;
                results[module] = Find(text, module, mode, threshold, limitPerModule);
            }

            return results;
        }

        /// <summary>跨模块一起查找并合并排序，便于一次性拿到最可能的答案。</summary>
        public IReadOnlyList<ResourceMatch> FindAcrossModules(
            string text,
            IEnumerable<string> modules,
            MatchMode mode = MatchMode.Contains,
            double threshold = 0.55,
            int limit = 50)
        {
            var all = new List<ResourceMatch>();

            foreach (var module in modules ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(module)) continue;

                var result = Find(text, module, mode, threshold, 0);
                all.AddRange(result.Matches);
            }

            if (mode == MatchMode.Fuzzy)
                all.Sort((a, b) => b.Score.CompareTo(a.Score));
            else
                all.Sort((a, b) =>
                {
                    int byText = string.CompareOrdinal(a.Text, b.Text);
                    return byText != 0 ? byText : a.Id.CompareTo(b.Id);
                });

            if (limit > 0 && all.Count > limit) return all.GetRange(0, limit);
            return all;
        }

        // ------------------------------------------------------------------ 正向：ID → 文本

        /// <summary>给定资源 ID，取出文本；找不到返回 null。</summary>
        public string GetText(string module, uint id, string language = null)
        {
            var match = FindById(module, id, language);
            return match == null ? null : match.Text;
        }

        /// <summary>给定资源 ID，取出完整结果；找不到返回 null。</summary>
        public ResourceMatch FindById(string module, uint id, string language = null)
        {
            var files = ModuleLocator.Resolve(module, SystemDirectory, language, false);
            string moduleReference = BuildModuleReference(module);

            foreach (var file in files)
            {
                IReadOnlyList<StringResource> resources;
                try
                {
                    resources = LoadResources(file);
                }
                catch (Exception ex)
                {
                    OnFileError?.Invoke(file.Path, ex);
                    continue;
                }

                foreach (var resource in resources)
                {
                    if (resource.Id != id) continue;

                    return new ResourceMatch
                    {
                        Id = resource.Id,
                        Text = resource.Text,
                        Score = 1.0,
                        ModuleReference = moduleReference,
                        SourceFile = file.Path,
                        Language = file.Language
                    };
                }
            }

            return null;
        }

        /// <summary>解析间接字符串并取出它的文本。</summary>
        public string ResolveIndirectString(string indirectString, string language = null)
        {
            IndirectString parsed;
            if (!IndirectString.TryParse(indirectString, out parsed)) return null;

            return GetText(parsed.ModuleFileName, parsed.StringId, language);
        }

        /// <summary>
        /// 只做「定位」不做读取：告诉你参数被理解成什么、会去读哪些文件。
        /// 结果为空时先调它，基本能一眼看出问题。
        /// </summary>
        public ModuleResolution ResolveDetailed(string module, string language = null, bool allLanguages = false)
        {
            return ModuleLocator.ResolveDetailed(module, SystemDirectory, language, allLanguages);
        }

        // ------------------------------------------------------------------ 列表

        /// <summary>列出某个模块的全部字符串资源。</summary>
        public IReadOnlyList<StringResource> GetAll(string module, string language = null, bool allLanguages = false)
        {
            ModuleResolution ignored;
            return GetAll(module, language, allLanguages, out ignored);
        }

        /// <summary>
        /// 列出某个模块的全部字符串资源，并输出定位过程。
        /// 返回空集合时，<paramref name="resolution"/> 会说明到底去哪个目录找了什么。
        /// </summary>
        public IReadOnlyList<StringResource> GetAll(
            string module,
            string language,
            bool allLanguages,
            out ModuleResolution resolution)
        {
            resolution = ModuleLocator.ResolveDetailed(module, SystemDirectory, language, allLanguages);
            var files = resolution.Files ?? new List<ModuleFile>();

            var list = new List<StringResource>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var file in files)
            {
                IReadOnlyList<StringResource> resources;
                try
                {
                    resources = LoadResources(file);
                }
                catch (Exception ex)
                {
                    OnFileError?.Invoke(file.Path, ex);
                    continue;
                }

                foreach (var resource in resources)
                {
                    string key = resource.Id.ToString(CultureInfo.InvariantCulture) + "\u0001" + resource.Text;
                    if (seen.Add(key)) list.Add(resource);
                }
            }

            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>列出模块有哪些语言 .mui。</summary>
        public IReadOnlyList<string> ListLanguages(string module)
        {
            return ModuleLocator.EnumerateLanguages(module, SystemDirectory);
        }

        // ------------------------------------------------------------------ 异步

        /// <summary>异步版 <see cref="Search"/>。</summary>
        public Task<ResourceSearchResult> SearchAsync(
            string module,
            ResourceQuery query,
            string language = null,
            bool allLanguages = false,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Search(module, query, language, allLanguages);
            }, cancellationToken);
        }

        /// <summary>异步版 <see cref="Find(string,string,MatchMode,double,int,string,bool)"/>。</summary>
        public Task<ResourceSearchResult> FindAsync(
            string text,
            string module = "shell32.dll",
            MatchMode mode = MatchMode.Contains,
            double threshold = 0.55,
            int limit = 50,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Find(text, module, mode, threshold, limit);
            }, cancellationToken);
        }

        // ------------------------------------------------------------------ 缓存

        /// <summary>清空已解析的字符串表缓存。</summary>
        public void ClearCache()
        {
            lock (_cacheLock) _cache.Clear();
        }

        private IReadOnlyList<StringResource> LoadResources(ModuleFile file)
        {
            if (!UseCache)
                return StringTableReader.Read(file.Path, file.Language, null);

            lock (_cacheLock)
            {
                IReadOnlyList<StringResource> cached;
                if (_cache.TryGetValue(file.Path, out cached)) return cached;

                var loaded = StringTableReader.Read(file.Path, file.Language, null);
                _cache[file.Path] = loaded;
                return loaded;
            }
        }

        private string BuildModuleReference(string module)
        {
            if (!string.IsNullOrEmpty(ModuleReferenceRoot))
                return ModuleReferenceRoot.EndsWith("\\", StringComparison.Ordinal)
                    ? ModuleReferenceRoot + ModuleLocator.NormalizeModuleName(module)
                    : ModuleReferenceRoot + "\\" + ModuleLocator.NormalizeModuleName(module);

            return ModuleLocator.BuildModuleReference(
                module, SystemDirectory ?? ModuleLocator.FindSystemDirectory());
        }

        // ------------------------------------------------------------------ 匹配

        private static bool IsMatch(ResourceQuery query, string text, out double score)
        {
            score = 1.0;

            string queryText = query.Text ?? string.Empty;
            string comparison = query.IgnoreCase ? text.ToLowerInvariant() : text;
            string needle = query.IgnoreCase ? queryText.ToLowerInvariant() : queryText;

            switch (query.Mode)
            {
                case MatchMode.Exact:
                    return string.Equals(comparison, needle, StringComparison.Ordinal);

                case MatchMode.Contains:
                    return needle.Length == 0 || comparison.IndexOf(needle, StringComparison.Ordinal) >= 0;

                case MatchMode.StartsWith:
                    return comparison.StartsWith(needle, StringComparison.Ordinal);

                case MatchMode.EndsWith:
                    return comparison.EndsWith(needle, StringComparison.Ordinal);

                case MatchMode.Regex:
                    return Regex.IsMatch(
                        text,
                        queryText,
                        query.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);

                case MatchMode.Fuzzy:
                    score = FuzzyMatcher.Similarity(needle, text);
                    return score >= query.Threshold;

                default:
                    return false;
            }
        }
    }
}
