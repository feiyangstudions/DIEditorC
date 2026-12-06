using System;
using System.Collections.Generic;
using System.IO;

namespace ShellResourceKit
{
    /// <summary>PE 资源目录中一个叶子数据项。</summary>
    public sealed class ResourceEntry
    {
        /// <summary>资源类型，字符串表为 6（RT_STRING）。</summary>
        public uint TypeId { get; internal set; }

        /// <summary>资源名（ID 形式时为其数值）。</summary>
        public uint NameId { get; internal set; }

        /// <summary>资源名是否为字符串而非数字 ID。</summary>
        public bool IsNamed { get; internal set; }

        /// <summary>语言 ID。</summary>
        public uint LanguageId { get; internal set; }

        /// <summary>数据在文件中的偏移。</summary>
        public long DataOffset { get; internal set; }

        /// <summary>数据长度（字节）。</summary>
        public int DataSize { get; internal set; }
    }

    /// <summary>
    /// 最小 PE 资源目录解析器：只读文件字节，不加载模块、不执行代码。
    /// 因此可以安全分析不受信任的 DLL，也能跨平台读取其它系统的 DLL / MUI。
    /// </summary>
    /// <remarks>
    /// 它绕开了 LoadLibrary 的 MUI 重定向：你可以明确指定读取主 DLL 还是某个语言目录下的 .mui。
    /// </remarks>
    public static class PeResourceReader
    {
        /// <summary>RT_STRING 资源类型号。</summary>
        public const uint TypeString = 6;

        /// <summary>判断文件是否是可解析的 PE 文件（不抛异常）。</summary>
        public static bool IsPortableExecutable(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var header = new byte[0x40];
                    if (stream.Read(header, 0, header.Length) < header.Length) return false;
                    if (header[0] != 'M' || header[1] != 'Z') return false;

                    int peOffset = BitConverter.ToInt32(header, 0x3C);
                    if (peOffset <= 0) return false;

                    stream.Position = peOffset;
                    var signature = new byte[4];
                    if (stream.Read(signature, 0, 4) < 4) return false;
                    return signature[0] == 'P' && signature[1] == 'E' && signature[2] == 0 && signature[3] == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>枚举指定类型的全部资源项。</summary>
        /// <exception cref="IOException">文件读取失败。</exception>
        /// <exception cref="InvalidDataException">不是合法的 PE 文件。</exception>
        public static IReadOnlyList<ResourceEntry> Enumerate(string path, uint typeId)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                return Enumerate(stream, typeId);
            }
        }

        /// <summary>枚举指定类型的全部资源项。</summary>
        public static IReadOnlyList<ResourceEntry> Enumerate(Stream stream, uint typeId)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));

            var result = new List<ResourceEntry>();

            long length = stream.Length;
            if (length < 0x40) throw new InvalidDataException("文件太小，不是有效的 PE。");

            byte[] dosHeader = ReadExactly(stream, 0, 0x40);
            if (dosHeader[0] != 'M' || dosHeader[1] != 'Z')
                throw new InvalidDataException("缺少 MZ 头，不是 PE 文件。");

            int peOffset = BitConverter.ToInt32(dosHeader, 0x3C);
            if (peOffset <= 0 || peOffset + 0x18 > length)
                throw new InvalidDataException("PE 头偏移非法。");

            byte[] peHeader = ReadExactly(stream, peOffset, 0x18);
            if (peHeader[0] != 'P' || peHeader[1] != 'E' || peHeader[2] != 0 || peHeader[3] != 0)
                throw new InvalidDataException("缺少 PE 签名，不是 PE 文件。");

            int numberOfSections = BitConverter.ToUInt16(peHeader, 6);
            int sizeOfOptionalHeader = BitConverter.ToUInt16(peHeader, 20);

            int optionalOffset = peOffset + 24;
            byte[] optional = ReadExactly(stream, optionalOffset, Math.Max(sizeOfOptionalHeader, 2));
            ushort magic = BitConverter.ToUInt16(optional, 0);

            int dataDirectoryOffset;
            if (magic == 0x20B) dataDirectoryOffset = 112;      // PE32+
            else if (magic == 0x10B) dataDirectoryOffset = 96;  // PE32
            else throw new InvalidDataException("未知的可选头格式：0x" + magic.ToString("X"));

            if (dataDirectoryOffset + 24 > optional.Length)
                throw new InvalidDataException("可选头太小，无法读取数据目录。");

            uint resourceRva = BitConverter.ToUInt32(optional, dataDirectoryOffset + 16);
            if (resourceRva == 0) return result;   // 没有资源表

            var sections = new List<Section>(numberOfSections);
            int sectionOffset = optionalOffset + sizeOfOptionalHeader;
            byte[] sectionTable = ReadExactly(stream, sectionOffset, numberOfSections * 40);
            for (int i = 0; i < numberOfSections; i++)
            {
                int baseIndex = i * 40;
                sections.Add(new Section
                {
                    VirtualSize = BitConverter.ToUInt32(sectionTable, baseIndex + 8),
                    VirtualAddress = BitConverter.ToUInt32(sectionTable, baseIndex + 12),
                    RawSize = BitConverter.ToUInt32(sectionTable, baseIndex + 16),
                    RawPointer = BitConverter.ToUInt32(sectionTable, baseIndex + 20)
                });
            }

            long resourceBase = RvaToOffset(sections, resourceRva);
            if (resourceBase < 0 || resourceBase + 16 > length)
                throw new InvalidDataException("资源表偏移非法。");

            foreach (var typeEntry in ReadEntries(stream, resourceBase))
            {
                if (typeEntry.IsNamed || typeEntry.Id != typeId || !typeEntry.IsDirectory) continue;

                long typeDirectory = resourceBase + typeEntry.Target;
                foreach (var nameEntry in ReadEntries(stream, typeDirectory))
                {
                    if (!nameEntry.IsDirectory) continue;

                    long nameDirectory = resourceBase + nameEntry.Target;
                    foreach (var languageEntry in ReadEntries(stream, nameDirectory))
                    {
                        if (languageEntry.IsDirectory) continue;

                        long dataEntryOffset = resourceBase + languageEntry.Target;
                        byte[] dataEntry = ReadExactly(stream, dataEntryOffset, 16);

                        uint dataRva = BitConverter.ToUInt32(dataEntry, 0);
                        int dataSize = BitConverter.ToInt32(dataEntry, 4);
                        if (dataSize <= 0) continue;

                        long dataOffset = RvaToOffset(sections, dataRva);
                        if (dataOffset < 0 || dataOffset + dataSize > length) continue;

                        result.Add(new ResourceEntry
                        {
                            TypeId = typeId,
                            NameId = nameEntry.Id,
                            IsNamed = nameEntry.IsNamed,
                            LanguageId = languageEntry.Id,
                            DataOffset = dataOffset,
                            DataSize = dataSize
                        });
                    }
                }
            }

            return result;
        }

        private struct Section
        {
            public uint VirtualAddress;
            public uint VirtualSize;
            public uint RawSize;
            public uint RawPointer;
        }

        private struct DirectoryEntry
        {
            public bool IsNamed;
            public uint Id;
            public bool IsDirectory;
            public uint Target;
        }

        private static List<DirectoryEntry> ReadEntries(Stream stream, long directoryOffset)
        {
            var entries = new List<DirectoryEntry>();
            if (directoryOffset < 0 || directoryOffset + 16 > stream.Length) return entries;

            byte[] header = ReadExactly(stream, directoryOffset, 16);
            int named = BitConverter.ToUInt16(header, 12);
            int ids = BitConverter.ToUInt16(header, 14);
            int total = named + ids;
            if (total <= 0) return entries;

            byte[] table = ReadExactly(stream, directoryOffset + 16, total * 8);
            for (int i = 0; i < total; i++)
            {
                uint nameField = BitConverter.ToUInt32(table, i * 8);
                uint offsetField = BitConverter.ToUInt32(table, i * 8 + 4);

                entries.Add(new DirectoryEntry
                {
                    IsNamed = (nameField & 0x80000000u) != 0,
                    Id = nameField & 0x7FFFFFFFu,
                    IsDirectory = (offsetField & 0x80000000u) != 0,
                    Target = offsetField & 0x7FFFFFFFu
                });
            }

            return entries;
        }

        private static long RvaToOffset(List<Section> sections, long rva)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                Section section = sections[i];
                uint size = section.VirtualSize > section.RawSize ? section.VirtualSize : section.RawSize;
                if (rva >= section.VirtualAddress && rva < (long)section.VirtualAddress + size)
                    return rva - section.VirtualAddress + section.RawPointer;
            }
            return -1;
        }

        private static byte[] ReadExactly(Stream stream, long offset, int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (offset < 0 || offset + count > stream.Length)
                throw new InvalidDataException("读取越界：偏移 " + offset + "，长度 " + count);

            var buffer = new byte[count];
            stream.Position = offset;

            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n <= 0) throw new InvalidDataException("文件意外结束。");
                read += n;
            }
            return buffer;
        }
    }
}
