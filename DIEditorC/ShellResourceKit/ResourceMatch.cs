using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ShellResourceKit
{
    /// <summary>一条查找结果。</summary>
    public sealed class ResourceMatch
    {
        /// <summary>资源 ID。</summary>
        public uint Id { get; internal set; }

        /// <summary>文本内容。</summary>
        public string Text { get; internal set; }

        /// <summary>相似度得分；非模糊模式下命中即 1.0。</summary>
        public double Score { get; internal set; }

        /// <summary>模块引用，可直接写回 desktop.ini。</summary>
        public string ModuleReference { get; internal set; }

        /// <summary>实际读取到的文件。</summary>
        public string SourceFile { get; internal set; }

        /// <summary>来源语言（如 zh-CN）；主模块为 null。</summary>
        public string Language { get; internal set; }

        /// <summary>按资源 ID 形式生成的间接字符串。</summary>
        public IndirectString IndirectString => IndirectString.ForResourceId(ModuleReference, Id);

        /// <summary>便捷写法，例如 <c>@%SystemRoot%\system32\shell32.dll,-21813</c>。</summary>
        public override string ToString()
        {
            return IndirectString + "  " + Text;
        }
    }

    /// <summary>查找结果集合，附带扫描统计。</summary>
    /// <remarks>
    /// 本类<b>从不抛异常</b>表示「没找到」。没找到就是 <see cref="HasMatches"/> 为 false、
    /// <see cref="First"/> 为 null。真正抛异常的是你接着写 <c>result.First.Id</c>。
    /// </remarks>
    public sealed class ResourceSearchResult
    {
        /// <summary>命中的条目（已按 Limit 截断）。永远非 null，可能为空集合。</summary>
        public IReadOnlyList<ResourceMatch> Matches { get; internal set; }

        /// <summary>截断前的命中总数；和 <see cref="Matches"/>.Count 比较可判断是否被 Limit 截掉。</summary>
        public int TotalMatchCount { get; internal set; }

        /// <summary>本次实际扫描的字符串条数。</summary>
        public int ScannedCount { get; internal set; }

        /// <summary>参与读取的文件。为 0 说明连文件都没定位到。</summary>
        public IReadOnlyList<ModuleFile> Files { get; internal set; }

        /// <summary>查询条件。</summary>
        public ResourceQuery Query { get; internal set; }

        /// <summary>定位过程（参数被如何理解、去哪个目录找了什么）。</summary>
        public ModuleResolution Resolution { get; internal set; }

        /// <summary>是否有命中。</summary>
        public bool HasMatches => Matches != null && Matches.Count > 0;

        /// <summary>取第一条命中（分数最高），没有则返回 null。</summary>
        public ResourceMatch First => HasMatches ? Matches[0] : null;

        /// <summary>尝试取第一条命中；没有命中返回 false，不会抛异常。</summary>
        public bool TryGetFirst(out ResourceMatch match)
        {
            match = First;
            return match != null;
        }

        /// <summary>是否被 Limit 截断。</summary>
        public bool IsTruncated => TotalMatchCount > (Matches == null ? 0 : Matches.Count);

        /// <summary>
        /// 没有命中时的原因说明；有命中返回 null。
        /// 用来区分「文件没找到」与「文件读了但没有匹配项」。
        /// </summary>
        public string FailureReason
        {
            get
            {
                if (HasMatches) return null;

                if (Files == null || Files.Count == 0)
                {
                    var sb = new StringBuilder("没有定位到任何文件。");
                    if (Resolution != null) sb.Append(" ").Append(Resolution.ToText());
                    return sb.ToString();
                }

                if (ScannedCount == 0)
                    return "文件找到了，但没有读到任何字符串资源（主 DLL 在 Vista 之后通常不含字符串表，"
                        + "需要对应的 .mui）。定位过程：" + (Resolution == null ? "(无)" : Resolution.ToText());

                return "扫描了 " + ScannedCount.ToString(CultureInfo.InvariantCulture)
                    + " 条字符串，没有匹配项。可以放宽匹配方式（Contains / Fuzzy）或降低阈值 "
                    + (Query == null ? "0.55" : Query.Threshold.ToString("0.00", CultureInfo.InvariantCulture)) + "。";
            }
        }

        public override string ToString()
        {
            return "Matches=" + (Matches == null ? 0 : Matches.Count)
                + " Total=" + TotalMatchCount
                + " Scanned=" + ScannedCount
                + " Files=" + (Files == null ? 0 : Files.Count);
        }
    }
}
