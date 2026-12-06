using System;

namespace ShellResourceKit
{
    /// <summary>一条字符串资源。</summary>
    public sealed class StringResource
    {
        /// <summary>资源 ID，与 <c>LoadString</c> 使用的 ID 一致。</summary>
        public uint Id { get; internal set; }

        /// <summary>文本内容（已去掉尾部 \0）。</summary>
        public string Text { get; internal set; }

        /// <summary>所在语言块的语言 ID，例如中文简体 0x0804。</summary>
        public ushort LanguageId { get; internal set; }

        /// <summary>所在字符串表块号（从 1 开始），ID = (BlockId - 1) * 16 + Slot。</summary>
        public uint BlockId { get; internal set; }

        /// <summary>块内槽位，0~15。</summary>
        public int Slot { get; internal set; }

        /// <summary>来源文件路径。</summary>
        public string SourceFile { get; internal set; }

        /// <summary>来源文件的语言目录名（如 zh-CN）；主模块为 null。</summary>
        public string Language { get; internal set; }

        public override string ToString()
        {
            return Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + Text;
        }
    }
}
