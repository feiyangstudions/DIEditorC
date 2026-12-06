using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ShellResourceKit
{
    /// <summary>一个参与读取的模块文件。</summary>
    public sealed class ModuleFile
    {
        /// <summary>绝对路径。</summary>
        public string Path { get; }

        /// <summary>语言目录名（如 zh-CN）；主模块为 null。</summary>
        public string Language { get; }

        /// <summary>是否为 .mui 附属文件。</summary>
        public bool IsMui => Language != null;

        public ModuleFile(string path, string language)
        {
            Path = path;
            Language = language;
        }

        public override string ToString()
        {
            return Path + (Language == null ? " (主模块)" : " (" + Language + ")");
        }
    }

    /// <summary>
    /// 一次「定位」的完整过程，用来回答「为什么我什么都没读到」。
    /// </summary>
    /// <remarks>
    /// <see cref="ModuleLocator.Resolve"/> 只返回文件列表；当你需要知道
    /// 它到底把参数理解成了目录还是文件、最终去哪个目录找了、有没有找到候选文件时，
    /// 用 <see cref="ModuleLocator.ResolveDetailed"/> 拿到本对象。
    /// </remarks>
    public sealed class ModuleResolution
    {
        /// <summary>最终使用的模块文件名，例如 shell32.dll。</summary>
        public string ModuleName { get; internal set; }

        /// <summary>作为「模块所在目录」（相当于 System32）使用的目录。</summary>
        public string BaseDirectory { get; internal set; }

        /// <summary>实际采用的语言目录名；null 表示未指定。</summary>
        public string Language { get; internal set; }

        /// <summary>按优先级排好的候选文件。</summary>
        public IReadOnlyList<ModuleFile> Files { get; internal set; }

        /// <summary>解析过程中的说明（参数被如何理解、缺了哪个文件、还有哪些语言可选）。</summary>
        public IReadOnlyList<string> Notes { get; internal set; }

        /// <summary>候选文件数量；为 0 时说明根本没找到要读的文件。</summary>
        public int FileCount => Files == null ? 0 : Files.Count;

        /// <summary>把解析过程写成多行文本，排查用。</summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("ModuleName    : " + (ModuleName ?? "(null)"));
            sb.AppendLine("BaseDirectory : " + (BaseDirectory ?? "(null)"));
            sb.AppendLine("Language      : " + (Language ?? "(未指定)"));
            sb.AppendLine("Files         : " + FileCount);
            if (Files != null)
                foreach (var file in Files) sb.AppendLine("  - " + file);
            if (Notes != null)
                foreach (var note in Notes) sb.AppendLine("Note: " + note);
            return sb.ToString();
        }

        public override string ToString()
        {
            return ToText();
        }
    }

    /// <summary>定位模块的主文件与各语言 .mui 文件。</summary>
    /// <remarks>
    /// <para>
    /// Windows 的字符串资源自 Vista 起放在 MUI 中。中文文本通常在
    /// <c>C:\Windows\System32\zh-CN\shell32.dll.mui</c>，主 <c>shell32.dll</c> 里往往没有字符串表。
    /// </para>
    /// <para>
    /// 因此这里接受三种写法，并且都会自动去同目录的语言子目录里找 .mui：
    /// 模块名（<c>shell32.dll</c>）、主模块完整路径（<c>C:\Windows\System32\shell32.dll</c>）、
    /// .mui 完整路径（<c>C:\Windows\System32\zh-CN\shell32.dll.mui</c>）。
    /// 另外也接受目录（<c>C:\Windows\System32</c> 或 <c>C:\Windows\System32\zh-CN</c>）。
    /// </para>
    /// </remarks>
    public static class ModuleLocator
    {
        private static readonly string[] KnownSystemDirectories =
        {
            @"C:\Windows\System32",
            @"C:\Windows\SysWOW64"
        };

        private static readonly Regex LanguageTagPattern = new Regex(
            @"^[A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$",
            RegexOptions.CultureInvariant);

        /// <summary>推测当前系统的 System32 目录；找不到返回 null。</summary>
        public static string FindSystemDirectory()
        {
            try
            {
                string system = Environment.SystemDirectory;
                if (!string.IsNullOrEmpty(system) && Directory.Exists(system)) return system;
            }
            catch
            {
                // 非 Windows 平台会抛，忽略即可
            }

            foreach (var directory in KnownSystemDirectories)
            {
                if (Directory.Exists(directory)) return directory;
            }

            string windows = Environment.GetEnvironmentVariable("SystemRoot")
                ?? Environment.GetEnvironmentVariable("windir");
            if (string.IsNullOrEmpty(windows)) return null;

            string candidate = Path.Combine(windows, "System32");
            return Directory.Exists(candidate) ? candidate : null;
        }

        /// <summary>把用户输入规范成模块文件名，例如 shell32 → shell32.dll、zh-CN\shell32.dll.mui → shell32.dll。</summary>
        public static string NormalizeModuleName(string module)
        {
            string name = string.IsNullOrWhiteSpace(module) ? "shell32.dll" : module.Trim();

            int separator = name.LastIndexOfAny(new[] { '\\', '/' });
            if (separator >= 0) name = name.Substring(separator + 1);

            if (name.EndsWith(".mui", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);

            if (name.Length == 0) return "shell32.dll";
            if (name.IndexOf('.') < 0) name += ".dll";
            return name;
        }

        /// <summary>
        /// 判断一个目录名是否像语言标签（zh-CN、en-US、de、zh-Hans-CN …）。
        /// 用于区分「C:\Windows\System32\zh-CN」与「C:\Windows\System32」。
        /// </summary>
        public static bool IsLanguageTag(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!LanguageTagPattern.IsMatch(name)) return false;

            // 排除 shell32 这类「字母+数字」的模块名残片（正则已挡掉，这里是双保险）
            return name.IndexOf('.') < 0;
        }

        /// <summary>
        /// 生成写回 desktop.ini / 注册表用的模块引用。
        /// 即使实际读取的是 .mui，引用也必须指向主模块，因此这里只输出 moduleName。
        /// </summary>
        public static string BuildModuleReference(string moduleName, string systemDirectory)
        {
            string name = NormalizeModuleName(moduleName);

            if (string.IsNullOrEmpty(systemDirectory))
                return @"%SystemRoot%\system32\" + name;

            // 若传入的就是 System32，用 %SystemRoot% 形式更通用（可跨机器复用）
            string system32 = FindSystemDirectory();
            if (system32 != null && PathsEqual(systemDirectory, system32))
                return @"%SystemRoot%\system32\" + name;

            return Path.Combine(systemDirectory, name);
        }

        /// <summary>
        /// 解析读取计划：按 指定语言 .mui → 主模块 的顺序给出候选文件。
        /// </summary>
        /// <param name="module">
        /// 模块名、主模块完整路径、.mui 完整路径，或模块所在目录（也可以直接给语言目录）。
        /// </param>
        /// <param name="systemDirectory">当作 System32 的目录；null 表示自动探测。给的是文件路径时以文件所在目录为准。</param>
        /// <param name="language">指定语言；null 表示跟随界面语言。</param>
        /// <param name="allLanguages">是否列出全部可用语言。</param>
        public static IReadOnlyList<ModuleFile> Resolve(
            string module,
            string systemDirectory = null,
            string language = null,
            bool allLanguages = false)
        {
            return ResolveDetailed(module, systemDirectory, language, allLanguages).Files;
        }

        /// <summary>
        /// 与 <see cref="Resolve"/> 相同，但返回完整过程，便于诊断「为什么读不到字符串」。
        /// </summary>
        public static ModuleResolution ResolveDetailed(
            string module,
            string systemDirectory = null,
            string language = null,
            bool allLanguages = false)
        {
            var notes = new List<string>();
            string input = string.IsNullOrWhiteSpace(module) ? "shell32.dll" : module.Trim();
            string lang = string.IsNullOrWhiteSpace(language) ? null : language.Trim();

            bool isDirectory = false;
            bool isFile = false;
            try { isDirectory = Directory.Exists(input); } catch { }
            if (!isDirectory)
            {
                try { isFile = File.Exists(input); } catch { }
            }

            string baseDirectory = string.IsNullOrEmpty(systemDirectory) ? null : systemDirectory;
            string moduleName = null;
            var explicitFiles = new List<ModuleFile>();

            if (isDirectory)
            {
                string trimmed = input.TrimEnd('\\', '/');
                string folderName = Path.GetFileName(trimmed);

                if (IsLanguageTag(folderName))
                {
                    string parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        baseDirectory = parent;
                        if (lang == null) lang = folderName;
                        notes.Add("参数是语言目录 " + folderName + "，上溯到模块目录：" + parent);
                    }
                    else
                    {
                        baseDirectory = trimmed;
                        notes.Add("参数是目录：" + trimmed);
                    }
                }
                else
                {
                    baseDirectory = trimmed;
                    notes.Add("参数是目录，按「模块所在目录」处理：" + trimmed);
                }

                notes.Add("目录形式没有模块名，默认使用 shell32.dll（需要别的模块请改用模块名 + systemDirectory 重载）。");
            }
            else if (isFile)
            {
                string fullPath = Path.GetFullPath(input);
                string fileName = Path.GetFileName(fullPath);
                bool isMui = fullPath.EndsWith(".mui", StringComparison.OrdinalIgnoreCase);

                moduleName = isMui ? fileName.Substring(0, fileName.Length - 4) : fileName;

                string fileDirectory = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(fileDirectory)) fileDirectory = ".";

                if (isMui)
                {
                    string folderName = Path.GetFileName(fileDirectory);
                    if (IsLanguageTag(folderName))
                    {
                        string parent = Path.GetDirectoryName(fileDirectory);
                        if (!string.IsNullOrEmpty(parent))
                        {
                            fileDirectory = parent;
                            if (lang == null) lang = folderName;
                        }
                    }
                    notes.Add("参数是 .mui 文件，语言取 " + (lang ?? "(未识别)") + "。");
                }
                else
                {
                    notes.Add("参数是主模块文件。主 DLL 在 Vista 之后通常不含字符串表，"
                        + "因此仍会在同目录下寻找 " + (lang ?? "对应语言") + " 的 .mui —— 语言参数不会被忽略。");
                }

                baseDirectory = fileDirectory;
                explicitFiles.Add(new ModuleFile(fullPath, isMui ? lang : null));
            }

            if (moduleName == null) moduleName = "shell32.dll";
            moduleName = NormalizeModuleName(moduleName);

            if (string.IsNullOrEmpty(baseDirectory))
            {
                baseDirectory = FindSystemDirectory() ?? Environment.CurrentDirectory;
                notes.Add("未提供目录，自动探测到：" + baseDirectory);
            }
            else
            {
                try { baseDirectory = Path.GetFullPath(baseDirectory); }
                catch { }
            }

            var files = new List<ModuleFile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<ModuleFile> add = file =>
            {
                if (file == null || string.IsNullOrEmpty(file.Path)) return;
                if (seen.Add(Path.GetFullPath(file.Path))) files.Add(file);
            };

            // 1) 明确指定的 .mui 优先（它就是用户点名要的那个语言）
            foreach (var file in explicitFiles)
                if (file.IsMui) add(file);

            // 2) 在 baseDirectory 下按语言找 .mui
            foreach (var candidateLanguage in GetLanguageCandidates(moduleName, baseDirectory, lang, allLanguages))
            {
                string mui = Path.Combine(baseDirectory, candidateLanguage, moduleName + ".mui");
                if (File.Exists(mui)) add(new ModuleFile(mui, candidateLanguage));
            }

            // 3) 明确指定的主模块文件
            foreach (var file in explicitFiles)
                if (!file.IsMui) add(file);

            // 4) baseDirectory 里的主模块（覆盖未被本地化的资源）
            string mainFile = Path.Combine(baseDirectory, moduleName);
            if (File.Exists(mainFile)) add(new ModuleFile(mainFile, null));

            if (files.Count == 0)
            {
                notes.Add("在 " + baseDirectory + " 下没有找到 " + moduleName
                    + " 本身，也没有找到任何语言子目录里的 " + moduleName + ".mui。");

                var available = EnumerateLanguages(moduleName, baseDirectory);
                if (available.Count > 0)
                {
                    var sb = new StringBuilder("该目录下确实存在这些语言的 .mui：");
                    for (int i = 0; i < available.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(available[i]);
                    }
                    sb.Append("。请检查 language 参数。");
                    notes.Add(sb.ToString());
                }
            }
            else if (lang != null && !HasLanguage(files, lang))
            {
                notes.Add("没有找到 " + lang + " 的 .mui，只能退回主模块；若主模块也不含字符串表，结果就会是空的。");
            }

            return new ModuleResolution
            {
                ModuleName = moduleName,
                BaseDirectory = baseDirectory,
                Language = lang,
                Files = files,
                Notes = notes
            };
        }

        private static bool HasLanguage(IReadOnlyList<ModuleFile> files, string language)
        {
            foreach (var file in files)
                if (file.Language != null && string.Equals(file.Language, language, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>列出模块在指定目录下有哪些语言 .mui。</summary>
        public static IReadOnlyList<string> EnumerateLanguages(string module, string systemDirectory = null)
        {
            var languages = new List<string>();

            string directory = systemDirectory ?? FindSystemDirectory();
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return languages;

            string moduleName = NormalizeModuleName(module) + ".mui";
            string[] subdirectories;
            try { subdirectories = Directory.GetDirectories(directory); }
            catch { return languages; }

            Array.Sort(subdirectories, StringComparer.OrdinalIgnoreCase);

            foreach (var sub in subdirectories)
            {
                string name = Path.GetFileName(sub);
                if (name.Length < 2) continue;

                bool exists;
                try { exists = File.Exists(Path.Combine(sub, moduleName)); }
                catch { exists = false; }

                if (exists) languages.Add(name);
            }

            return languages;
        }

        private static IEnumerable<string> GetLanguageCandidates(
            string moduleName, string directory, string language, bool allLanguages)
        {
            if (!string.IsNullOrWhiteSpace(language))
            {
                yield return language.Trim();
                yield break;
            }

            if (allLanguages)
            {
                foreach (var item in EnumerateLanguages(moduleName, directory))
                    yield return item;
                yield break;
            }

            // 界面语言 → 主语言 → 安装语言 → 常见兜底
            var preferred = new[]
            {
                CultureInfo.CurrentUICulture.Name,
                CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
                CultureInfo.InstalledUICulture.Name,
                "zh-CN",
                "en-US"
            };

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in preferred)
            {
                if (string.IsNullOrWhiteSpace(item)) continue;
                if (!seen.Add(item)) continue;
                yield return item;
            }
        }

        private static bool PathsEqual(string a, string b)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(a).TrimEnd('\\'),
                    Path.GetFullPath(b).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
