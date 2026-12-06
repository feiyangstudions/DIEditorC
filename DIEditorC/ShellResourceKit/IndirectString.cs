using System;
using System.Globalization;

namespace ShellResourceKit
{
    /// <summary>
    /// 表示一个 Shell 间接字符串，形如 <c>@%SystemRoot%\system32\shell32.dll,-21829</c>。
    /// </summary>
    /// <remarks>
    /// 语法：<c>@&lt;模块路径&gt;,-&lt;资源ID&gt;</c>。
    /// 资源号为负数表示「资源 ID」，正数或零表示「字符串表索引」。
    /// desktop.ini 的 LocalizedResourceName、注册表的 MUI 字符串都使用这种写法。
    /// </remarks>
    public sealed class IndirectString : IEquatable<IndirectString>
    {
        /// <summary>模块路径原文，可能含 %SystemRoot% 等环境变量。</summary>
        public string ModulePath { get; }

        /// <summary>资源号原文：负数表示资源 ID，正数/零表示字符串表索引。</summary>
        public int ResourceNumber { get; }

        /// <summary>资源号是否以「负数 = 资源 ID」的形式书写。</summary>
        public bool IsResourceId => ResourceNumber < 0;

        /// <summary>
        /// 用于 LoadString 的字符串 ID。资源 ID r 对应的 ID 是 r 的绝对值；索引形式原样返回。
        /// </summary>
        public uint StringId => (uint)Math.Abs(ResourceNumber);

        /// <summary>模块文件名（去掉目录，保留扩展名），例如 shell32.dll。</summary>
        public string ModuleFileName
        {
            get
            {
                if (string.IsNullOrEmpty(ModulePath)) return string.Empty;
                int index = ModulePath.LastIndexOfAny(new[] { '\\', '/' });
                return index < 0 ? ModulePath : ModulePath.Substring(index + 1);
            }
        }

        /// <summary>
        /// 展开环境变量后的模块路径，例如
        /// <c>%SystemRoot%\system32\shell32.dll</c> → <c>C:\Windows\system32\shell32.dll</c>。
        /// 展开失败时原样返回。
        /// </summary>
        public string ExpandedModulePath
        {
            get
            {
                if (string.IsNullOrEmpty(ModulePath)) return string.Empty;

                try
                {
                    return Environment.ExpandEnvironmentVariables(ModulePath);
                }
                catch
                {
                    return ModulePath;
                }
            }
        }

        private IndirectString(string modulePath, int resourceNumber)
        {
            ModulePath = modulePath;
            ResourceNumber = resourceNumber;
        }

        /// <summary>解析间接字符串；格式不合法时返回 false。</summary>
        public static bool TryParse(string value, out IndirectString result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(value)) return false;

            string text = value.Trim();
            if (text[0] != '@') return false;

            int comma = text.LastIndexOf(',');
            if (comma < 1 || comma >= text.Length - 1) return false;

            string module = text.Substring(1, comma - 1).Trim();
            string number = text.Substring(comma + 1).Trim();
            if (module.Length == 0) return false;

            int resourceNumber;
            if (!int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out resourceNumber))
                return false;

            result = new IndirectString(module, resourceNumber);
            return true;
        }

        /// <summary>解析间接字符串；格式不合法时抛出 <see cref="FormatException"/>。</summary>
        public static IndirectString Parse(string value)
        {
            IndirectString result;
            if (!TryParse(value, out result))
                throw new FormatException("不是合法的间接字符串：" + value);
            return result;
        }

        /// <summary>按「资源 ID」形式构造，输出带负号，可直接写进 desktop.ini。</summary>
        public static IndirectString ForResourceId(string modulePath, uint resourceId)
        {
            return new IndirectString(modulePath, -(int)resourceId);
        }

        /// <summary>按「字符串表索引」形式构造，输出不带负号。</summary>
        public static IndirectString ForStringIndex(string modulePath, uint index)
        {
            return new IndirectString(modulePath, (int)index);
        }

        public override string ToString()
        {
            return "@" + ModulePath + "," + ResourceNumber.ToString(CultureInfo.InvariantCulture);
        }

        public bool Equals(IndirectString other)
        {
            if (ReferenceEquals(other, null)) return false;
            return string.Equals(ModulePath, other.ModulePath, StringComparison.OrdinalIgnoreCase)
                && ResourceNumber == other.ResourceNumber;
        }

        public override bool Equals(object obj) => Equals(obj as IndirectString);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((ModulePath == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(ModulePath)) * 397)
                    ^ ResourceNumber;
            }
        }
    }
}
