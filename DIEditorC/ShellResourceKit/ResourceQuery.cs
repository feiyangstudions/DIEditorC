using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ShellResourceKit
{
    /// <summary>匹配方式。</summary>
    public enum MatchMode
    {
        /// <summary>完全相等（可忽略大小写）。</summary>
        Exact = 0,

        /// <summary>包含子串（默认）。</summary>
        Contains = 1,

        /// <summary>以指定文本开头。</summary>
        StartsWith = 2,

        /// <summary>以指定文本结尾。</summary>
        EndsWith = 3,

        /// <summary>正则表达式。</summary>
        Regex = 4,

        /// <summary>模糊匹配：编辑距离 + 二元组 Dice + 子序列。</summary>
        Fuzzy = 5
    }

    /// <summary>查询选项。</summary>
    public sealed class ResourceQuery
    {
        /// <summary>要查找的文本。</summary>
        public string Text { get; set; }

        /// <summary>匹配方式，默认 <see cref="MatchMode.Contains"/>。</summary>
        public MatchMode Mode { get; set; } = MatchMode.Contains;

        /// <summary>是否忽略大小写，默认 true。</summary>
        public bool IgnoreCase { get; set; } = true;

        /// <summary>模糊匹配的相似度阈值，0~1，默认 0.55。</summary>
        public double Threshold { get; set; } = 0.55;

        /// <summary>最多返回多少条，0 表示不限。</summary>
        public int Limit { get; set; } = 50;

        /// <summary>是否把空字符串也算作候选。</summary>
        public bool IncludeEmpty { get; set; }

        /// <summary>结果按分数降序（模糊模式默认开启）。</summary>
        public bool SortByScore { get; set; }

        public ResourceQuery()
        {
        }

        public ResourceQuery(string text)
        {
            Text = text;
        }

        /// <summary>创建一个模糊查询。</summary>
        public static ResourceQuery Fuzzy(string text, double threshold = 0.55)
        {
            return new ResourceQuery(text)
            {
                Mode = MatchMode.Fuzzy,
                Threshold = threshold,
                SortByScore = true
            };
        }

        /// <summary>创建一个精确查询。</summary>
        public static ResourceQuery Exact(string text)
        {
            return new ResourceQuery(text) { Mode = MatchMode.Exact };
        }
    }

    /// <summary>模糊相似度计算。</summary>
    public static class FuzzyMatcher
    {
        /// <summary>
        /// 综合相似度：取 编辑距离比 / 二元组 Dice / 子序列比例 三者最大值，
        /// 并处理「互为子串」的情形。
        /// </summary>
        public static double Similarity(string query, string candidate)
        {
            string a = Normalize(query);
            string b = Normalize(candidate);

            if (a.Length == 0 && b.Length == 0) return 1.0;
            if (a.Length == 0 || b.Length == 0) return 0.0;

            double best = LevenshteinRatio(a, b);

            double dice = DiceCoefficient(a, b);
            if (dice > best) best = dice;

            double subsequence = SubsequenceRatio(a, b) * 0.95;
            if (subsequence > best) best = subsequence;

            // 互为子串时给一个下限，避免长串把短串的相关性稀释掉，
            // 也避免「用户」匹配「用户账户控制」时得分过低
            if (b.IndexOf(a, StringComparison.Ordinal) >= 0)
            {
                double ratio = (double)a.Length / b.Length;
                double floor = 0.70 + 0.30 * ratio;
                if (floor > best) best = floor;
            }
            else if (a.IndexOf(b, StringComparison.Ordinal) >= 0)
            {
                double ratio = (double)b.Length / a.Length;
                double floor = 0.70 + 0.30 * ratio;
                if (floor > best) best = floor;
            }

            return best > 1.0 ? 1.0 : best;
        }

        /// <summary>归一化：转小写、空白折叠。</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var builder = new StringBuilder(text.Length);
            bool lastWasSpace = false;

            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) builder.Append(' ');
                    lastWasSpace = true;
                }
                else
                {
                    builder.Append(char.ToLowerInvariant(c));
                    lastWasSpace = false;
                }
            }

            return builder.ToString().Trim();
        }

        /// <summary>归一化编辑距离相似度，1 表示完全相同。</summary>
        public static double LevenshteinRatio(string a, string b)
        {
            a = a ?? string.Empty;
            b = b ?? string.Empty;

            int max = Math.Max(a.Length, b.Length);
            if (max == 0) return 1.0;

            return 1.0 - (double)LevenshteinDistance(a, b) / max;
        }

        /// <summary>编辑距离（滚动数组，O(min(n,m)) 内存）。</summary>
        public static int LevenshteinDistance(string a, string b)
        {
            a = a ?? string.Empty;
            b = b ?? string.Empty;

            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;

            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];

            for (int j = 0; j <= b.Length; j++) previous[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;

                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int min = Math.Min(
                        Math.Min(previous[j] + 1, current[j - 1] + 1),
                        previous[j - 1] + cost);

                    current[j] = min;
                }

                var swap = previous;
                previous = current;
                current = swap;
            }

            return previous[b.Length];
        }

        /// <summary>二元组 Dice 系数，对中文短词比纯编辑距离更贴合语感。</summary>
        public static double DiceCoefficient(string a, string b)
        {
            a = a ?? string.Empty;
            b = b ?? string.Empty;

            if (a.Length < 2 || b.Length < 2)
                return string.Equals(a, b, StringComparison.Ordinal) ? 1.0 : 0.0;

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < a.Length - 1; i++)
            {
                string gram = a.Substring(i, 2);
                int value;
                counts.TryGetValue(gram, out value);
                counts[gram] = value + 1;
            }

            int matches = 0;
            int candidateGrams = 0;

            for (int i = 0; i < b.Length - 1; i++)
            {
                string gram = b.Substring(i, 2);
                candidateGrams++;

                int value;
                if (counts.TryGetValue(gram, out value) && value > 0)
                {
                    matches++;
                    counts[gram] = value - 1;
                }
            }

            int queryGrams = a.Length - 1;
            return 2.0 * matches / (queryGrams + candidateGrams);
        }

        /// <summary>查询串有多少比例的字符按顺序出现在候选串中。</summary>
        public static double SubsequenceRatio(string query, string candidate)
        {
            query = query ?? string.Empty;
            candidate = candidate ?? string.Empty;
            if (query.Length == 0) return 0.0;

            int matched = 0;
            int cursor = 0;

            foreach (char c in query)
            {
                int index = candidate.IndexOf(c, cursor);
                if (index < 0) continue;
                matched++;
                cursor = index + 1;
            }

            return (double)matched / query.Length;
        }
    }
}
