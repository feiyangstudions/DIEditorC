using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ShellResourceKit
{
    /// <summary>读取 RT_STRING 字符串表。</summary>
    /// <remarks>
    /// <para>
    /// RT_STRING 的结构：资源名（NameId）是块号，每块固定容纳 16 条字符串，
    /// 每条前置 2 字节表示字符数，长度为 0 表示空槽。
    /// </para>
    /// <para>
    /// <b>关键换算：块号从 1 开始</b>。Windows 的规则是
    /// <c>块号 = ID / 16 + 1</c>，所以反推
    /// <c>ID = (块号 - 1) * 16 + 槽位</c>。
    /// 用 <c>块号 * 16 + 槽位</c> 会整体偏大 16，正是很多人对不上号的原因。
    /// </para>
    /// </remarks>
    public static class StringTableReader
    {
        /// <summary>每个字符串表块的固定条数。</summary>
        public const int StringsPerBlock = 16;

        /// <summary>
        /// 把「块号 + 槽位」换算成 LoadString 使用的字符串 ID。
        /// 块号从 1 开始，因此是 <c>(块号 - 1) * 16 + 槽位</c>。
        /// </summary>
        public static uint GetStringId(uint blockId, int slot)
        {
            return (blockId - 1) * (uint)StringsPerBlock + (uint)slot;
        }

        /// <summary>把字符串 ID 换算成「块号」。</summary>
        public static uint GetBlockId(uint id)
        {
            return id / (uint)StringsPerBlock + 1;
        }

        /// <summary>把字符串 ID 换算成块内槽位（0-15）。</summary>
        public static int GetSlot(uint id)
        {
            return (int)(id % (uint)StringsPerBlock);
        }

        /// <summary>读取文件中的全部字符串资源。</summary>
        public static IReadOnlyList<StringResource> Read(string path)
        {
            return Read(path, null, null);
        }

        /// <summary>读取文件中的全部字符串资源。</summary>
        /// <param name="path">DLL 或 .mui 的路径。</param>
        /// <param name="language">标注到结果上的语言名，可为 null。</param>
        /// <param name="fileBytes">已读入的字节（避免重复 IO），可为 null。</param>
        public static IReadOnlyList<StringResource> Read(string path, string language, byte[] fileBytes)
        {
            var list = new List<StringResource>();
            if (!File.Exists(path)) return list;

            byte[] data = fileBytes ?? File.ReadAllBytes(path);
            IReadOnlyList<ResourceEntry> entries;

            using (var stream = new MemoryStream(data, false))
            {
                entries = PeResourceReader.Enumerate(stream, PeResourceReader.TypeString);
            }

            foreach (var entry in entries)
            {
                long cursor = entry.DataOffset;
                long end = Math.Min(entry.DataOffset + entry.DataSize, data.Length);

                for (int slot = 0; slot < StringsPerBlock; slot++)
                {
                    if (cursor + 2 > end) break;

                    int charCount = data[cursor] | (data[cursor + 1] << 8);
                    cursor += 2;

                    string text = string.Empty;
                    if (charCount > 0)
                    {
                        if (cursor + charCount * 2 > end) break;
                        text = Encoding.Unicode.GetString(data, (int)cursor, charCount * 2);
                        cursor += charCount * 2;
                    }

                    if (text.Length == 0) continue;

                    list.Add(new StringResource
                    {
                        Id = GetStringId(entry.NameId, slot),
                        Text = text.TrimEnd('\0'),
                        LanguageId = (ushort)entry.LanguageId,
                        BlockId = entry.NameId,
                        Slot = slot,
                        SourceFile = path,
                        Language = language
                    });
                }
            }

            return list;
        }

        /// <summary>按 ID 精确取一条字符串；不存在时返回 null。</summary>
        public static StringResource FindById(string path, uint id)
        {
            uint blockId = GetBlockId(id);
            foreach (var entry in PeResourceReader.Enumerate(path, PeResourceReader.TypeString))
            {
                if (entry.NameId != blockId) continue;

                byte[] data = File.ReadAllBytes(path);
                long cursor = entry.DataOffset;
                long end = Math.Min(entry.DataOffset + entry.DataSize, data.Length);

                for (int slot = 0; slot < StringsPerBlock; slot++)
                {
                    if (cursor + 2 > end) break;

                    int charCount = data[cursor] | (data[cursor + 1] << 8);
                    cursor += 2;

                    string text = string.Empty;
                    if (charCount > 0)
                    {
                        if (cursor + charCount * 2 > end) break;
                        text = Encoding.Unicode.GetString(data, (int)cursor, charCount * 2);
                        cursor += charCount * 2;
                    }

                    if (GetStringId(blockId, slot) != id) continue;
                    if (text.Length == 0) return null;

                    return new StringResource
                    {
                        Id = id,
                        Text = text.TrimEnd('\0'),
                        LanguageId = (ushort)entry.LanguageId,
                        BlockId = blockId,
                        Slot = slot,
                        SourceFile = path
                    };
                }
            }

            return null;
        }
    }
}
