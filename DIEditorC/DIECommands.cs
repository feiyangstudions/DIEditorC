using DIEditor.Core;
using FToolkit.BetterConsole.Commands;
using FToolkit.BetterConsole.Terminal;
using FToolkit.BetterConsole.Util;
using System.Text;
using static DIEditorC.DIEditorC;

namespace DIEditorC;

internal sealed class DIEState
{
    public string CurrentDirectory = Environment.CurrentDirectory;
    public DIEModes CurrentState = DIEModes.Select;
    public DIContent dIContent = new DIContent();
}

internal static class DIECommands
{
    public static void Register(CommandRegistry<DIEState> registry)
    {
        registry.Register(new CommandInfo<DIEState>("sel", "sel <目录>", "选择编辑的目录，不会加载该目录", Sel, "select", "cd", "changedir"));
        registry.Register(new CommandInfo<DIEState>("selmode", "selmode", "切换到选择模式", SelMode, "selectmode"));
        registry.Register(new CommandInfo<DIEState>("set", "set <操作> [子操作] <值> [值2]", "写入一条配置(具体用法请输入typelist)", Set));
        registry.Register(new CommandInfo<DIEState>("typelist", "typelist", "显示可以设置的类型表", TypeList, "showtype"));
        registry.Register(new CommandInfo<DIEState>("del", "del <类型>", "删除一条配置", DelSingle, "delete"));
        registry.Register(new CommandInfo<DIEState>("rm", "rm", "删除当前目录的desktop.ini", DelAll, "remove"));
        registry.Register(new CommandInfo<DIEState>("edit", "edit", "切换到编辑模式", EditMode, "editmode"));
        registry.Register(new CommandInfo<DIEState>("printraw", "printraw", "打印当前的desktop.ini内容（文本形式）", PrintRaw));
        registry.Register(new CommandInfo<DIEState>("print", "print", "打印当前的desktop.ini内容（表形式）", Print));
        registry.Register(new CommandInfo<DIEState>("save", "save [--file-only|-f] [--no-system-file|-s] [--no-hidden-file|-h] [--force-ansi-encoding|-a]", "保存配置并生成desktop.ini", Save));
        registry.Register(new CommandInfo<DIEState>("cls", "cls", "清屏", _ => { ConsoleScreen.Clear(); return true; }, "clear"));
        registry.Register(new CommandInfo<DIEState>("gen", "gen", "切换到生成模式", Gen, "generate", "generatemode", "genmode"));
        registry.Register(new CommandInfo<DIEState>("saveas", "saveas <路径>", "将当前配置另存为为任意文件(仅生成模式可用)", SaveAs));
        registry.Register(new CommandInfo<DIEState>("import", "import <路径>", "从自定义文件导入配置", Import, "importfrom"));
        registry.Register(new CommandInfo<DIEState>("help", "help", "显示帮助", Help, "?"));
        registry.Register(new CommandInfo<DIEState>("exit", "exit", "退出程序", _ => false, "quit", "q"));
    }

    static bool EditMode(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState == DIEModes.Edit)
        {
            ctx.Warn("当前已经是编辑模式");
            return true;
        }
        var dipath = Path.Combine(CurrentEditor.CurrentDirectory, "desktop.ini");
        if (File.Exists(dipath))
        {
            ctx.Write("正在加载当前目录的desktop.ini文件...", AnsiColor.BrightBlack);
            var parser = new DIParser();
            CurrentEditor.dIContent = parser.Load(dipath);
            ctx.Write("加载完成", AnsiColor.BrightBlack);
        }
        ctx.UserState.CurrentState = DIEModes.Edit;
        ctx.Write("已切换到编辑模式");
        return true;
    }

    static bool Sel(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState != DIEModes.Select)
        {
            ctx.Warn($"当前模式 {ctx.UserState.CurrentState} 不支持此操作，请切换到选择(Select)模式");
            return true;
        }
        if (ctx.Args.Count != 1 && ctx.Args.Count != 0) { ctx.Warn("命令语法不正确。\n用法: sel <目录>\n或 sel"); return true; }
        switch (ctx.Args.Count)
        {
            case 0:
                ctx.Write("当前选择的目录为: " + Ansi.Sgr(AnsiColor.Cyan) + CurrentEditor.CurrentDirectory + Ansi.Reset);
                return true;
            case 1:
                break;
        }
        if (Directory.Exists(ctx.Args[0]))
        {
            CurrentEditor.CurrentDirectory = Path.GetFullPath(ctx.Args[0]);
            ctx.Write("选择目录为: " + Ansi.Sgr(AnsiColor.Cyan) + CurrentEditor.CurrentDirectory + Ansi.Reset);
        }
        else if (File.Exists(ctx.Args[0]))
        {
            ctx.Error("选择的路径是文件而不是目录: " + Ansi.Sgr(AnsiColor.Red) + ctx.Args[0] + Ansi.Reset);
        } else
        {
            ctx.Error("选择的目录不存在: " + Ansi.Sgr(AnsiColor.Red) + ctx.Args[0] + Ansi.Reset);
        }
        return true;
    }

    static bool SelMode(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState == DIEModes.Select)
        {
            ctx.Warn("当前已经是选择模式");
            return true;
        }
        CurrentEditor.dIContent = new DIContent();
        ctx.UserState.CurrentState = DIEModes.Select;
        ctx.Write("已切换到选择模式");
        return true;
    }

    static bool TypeList(CommandContext<DIEState> ctx)
    {
        var output = $"""
            {Ansi.Sgr(AnsiColor.BrightBlue)}set name <新名称> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}自定义名称 {Ansi.Sgr(AnsiColor.BrightBlack)}(.ShellClassInfo.LocalizedResourceName){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set icon <新图标路径> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}图标路径 {Ansi.Sgr(AnsiColor.BrightBlack)}(.ShellClassInfo.IconResource){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set iconindex <新图标索引> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}图标索引 {Ansi.Sgr(AnsiColor.BrightBlack)}(.ShellClassInfo.IconResource){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set infotip <新悬停提示> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}鼠标悬停提示 {Ansi.Sgr(AnsiColor.BrightBlack)}(.ShellClassInfo.InfoTip){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set filenames add <原文件名> <新文件名> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}添加自定义文件名 {Ansi.Sgr(AnsiColor.BrightBlack)}(LocalizedFileNames){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set filenames remove <原文件名> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}删除自定义文件名 {Ansi.Sgr(AnsiColor.BrightBlack)}(LocalizedFileNames){Ansi.Reset}
            {Ansi.Sgr(AnsiColor.BrightBlue)}set filenames ren <原文件名> <新自定义名称> {Ansi.Sgr(AnsiColor.Cyan)}=> {Ansi.Sgr(AnsiColor.BrightGreen)}修改某个文件的自定义文件名{Ansi.Sgr(AnsiColor.BrightBlack)}(LocalizedFileNames){Ansi.Reset}
            """;
        ctx.Write(output);
        return true;
    }

    static bool Set(CommandContext<DIEState> ctx)
    {
        if (ctx.Args.Count < 2 || ctx.Args.Count > 4) { ctx.Warn("命令语法不正确。\n用法: set <操作> [子操作] <值> [值2]\n可用操作: name, icon, iconindex, infotip, filenames"); return true; }
        if (ctx.UserState.CurrentState != DIEModes.Edit && ctx.UserState.CurrentState != DIEModes.Generate)
        {
            ctx.Warn($"当前模式({ctx.UserState.CurrentState.ToString()})不允许设置配置，请先切换到编辑(Edit)模式或生成(Generate)模式");
            return true;
        }
        switch (ctx.Args[0])
        {
            case "name":
                if (ctx.Args.Count != 2) { ctx.Warn("命令语法不正确。\n用法: set name <新名称>"); return true; }
                CurrentEditor.dIContent.CustomName = ctx.Args[1];
                ctx.Write($"已设置文件夹自定义名称为: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[1]}{Ansi.Reset}");
                break;
            case "icon":
                if (ctx.Args.Count != 2) { ctx.Warn("命令语法不正确。\n用法: set icon <新图标路径>"); return true; }
                string path;
                if (ctx.Args[1].StartsWith("@")) path = Environment.ExpandEnvironmentVariables(ctx.Args[1].Substring(1));
                else path = ctx.Args[1];
                if (!File.Exists(path))
                {
                    ctx.Warn("指定的图标文件不存在 (如果您要使用环境变量，请以 @ 开头)");
                    return true;
                }
                CurrentEditor.dIContent.CustomIconPath = ctx.Args[1];
                ctx.Write($"已设置文件夹图标路径为: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[1]}{Ansi.Reset}");
                break;
            case "iconindex":
                if (ctx.Args.Count != 2) { ctx.Warn("命令语法不正确。\n用法: set iconindex <新图标索引>"); return true; }
                try
                {
                    CurrentEditor.dIContent.CustomIconIndex = int.Parse(ctx.Args[1]);
                } catch (FormatException)
                {
                    ctx.Warn("索引必须是整数");
                    return true;
                }
                ctx.Write($"已设置文件夹图标索引为: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[1]}{Ansi.Reset}");
                break;
            case "infotip":
                if (ctx.Args.Count != 2) { ctx.Warn("命令语法不正确。\n用法: set infotip <新悬停提示>"); return true; }
                CurrentEditor.dIContent.CustomTooltip = ctx.Args[1];
                ctx.Write($"已设置文件夹悬停提示为: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[1]}{Ansi.Reset}");
                break;
            case "filenames":
                if (ctx.Args.Count < 3) { ctx.Warn("命令语法不正确。\n用法: set filenames <操作> <值> [值2]"); return true; }
                switch (ctx.Args[1])
                {
                    case "add":
                        if (ctx.Args.Count != 4) { ctx.Warn("命令语法不正确。\n用法: set filenames add <原文件名> <新文件名>"); return true; }
                        if (CurrentEditor.dIContent.CustomFileName == null) CurrentEditor.dIContent.CustomFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (!Path.Exists(Path.Combine(CurrentEditor.CurrentDirectory, ctx.Args[2])))
                        {
                            ctx.Warn($"指定的原文件名不存在: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[2]}");
                            return true;
                        }
                        if (CurrentEditor.dIContent.CustomFileName.ContainsKey(ctx.Args[2]))
                        {
                            ctx.Warn($"已存在自定义文件名: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[2]}");
                            ctx.Warn("请使用 \"set filenames ren <原文件名> <新自定义名称>\" 来修改");
                            return true;
                        }
                        CurrentEditor.dIContent.CustomFileName[ctx.Args[2]] = ctx.Args[3];
                        ctx.Write($"已添加自定义文件名: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[2]} {Ansi.Sgr(AnsiColor.BrightBlue)}=> {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[3]}");
                        break;
                    case "remove":
                        if (ctx.Args.Count != 3) { ctx.Warn("命令语法不正确。\n用法: set filenames remove <原文件名>"); return true; }
                        if (CurrentEditor.dIContent.CustomFileName != null)
                        {
                            if (CurrentEditor.dIContent.CustomFileName.ContainsKey(ctx.Args[2]))
                            {
                                CurrentEditor.dIContent.CustomFileName.Remove(ctx.Args[2]);
                                ctx.Write("已删除自定义文件名: " + Ansi.Sgr(AnsiColor.Cyan) + ctx.Args[2] + Ansi.Reset);
                            }
                            else
                            {
                                ctx.Warn($"未找到自定义文件名: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[2]}{Ansi.Reset}");
                                return true;
                            }
                        }
                        break;
                    case "ren":
                        if (ctx.Args.Count != 4) { ctx.Warn("命令语法不正确。\n用法: set filenames ren <原文件名> <新自定义名称>"); return true; }
                        if (CurrentEditor.dIContent.CustomFileName != null)
                        {
                            if (CurrentEditor.dIContent.CustomFileName.ContainsKey(ctx.Args[2]))
                            {
                                CurrentEditor.dIContent.CustomFileName[ctx.Args[2]] = ctx.Args[3];
                            }
                            else
                            {
                                ctx.Warn($"未找到自定义文件名: {Ansi.Sgr(AnsiColor.Cyan)}{ctx.Args[2]}{Ansi.Reset}");
                                ctx.Warn($"请使用 \"set filenames add <原文件名> <新文件名>\" 来添加");
                                return true;
                            }
                        }
                        break;
                    default:
                        ctx.Warn("命令语法不正确。\n用法: set filenames <操作> <值> [值2]\n可用操作: add, remove, ren");
                        return true;
                }
                break;
            default:
                ctx.Warn("命令语法不正确。\n用法: set <操作> [子操作] <值> [值2]\n可用操作: name, icon, iconindex, infotip, filenames");
                return true;
        }

        return true;
    }

    static bool DelSingle(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState != DIEModes.Edit)
        {
            ctx.Warn($"当前模式 {ctx.UserState.CurrentState} 不支持此操作，请切换到编辑(Edit)模式");
            return true;
        }
        if (ctx.Args.Count != 1) { ctx.Warn("命令语法不正确。\n用法: del <类型>"); return true; }

        switch (ctx.Args[0])
        {
            case "name":
                CurrentEditor.dIContent.CustomName = "";
                ctx.Write("已删除自定义名称");
                break;
            case "icon":
                CurrentEditor.dIContent.CustomIconPath = "";
                ctx.Write("已删除自定义图标路径");
                break;
            case "iconindex":
                CurrentEditor.dIContent.CustomIconIndex = 0;
                ctx.Write("已删除自定义图标索引");
                break;
            case "infotip":
                CurrentEditor.dIContent.CustomTooltip = "";
                ctx.Write("已删除自定义悬停提示");
                break;
            case "filenames":
                CurrentEditor.dIContent.CustomFileName.Clear();
                ctx.Write("已删除所有自定义文件名");
                break;
            default:
                ctx.Warn("命令语法不正确。\n用法: del <类型>\n可用类型: name, icon, iconindex, infotip, filenames");
                return true;
        }

        return true;
    }

    static bool DelAll(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState != DIEModes.Edit)
        {
            ctx.Warn($"当前模式 {ctx.UserState.CurrentState} 不支持此操作，请切换到编辑(Edit)模式");
            return true;
        }
        if (ctx.Args.Count != 0) { ctx.Warn("命令语法不正确。\n用法: rm"); return true; }
        var dipath = Path.Combine(CurrentEditor.CurrentDirectory, "desktop.ini");
        if (!File.Exists(dipath))
        {
            ctx.Warn("当前目录不存在desktop.ini文件");
            return true;
        }
        try
        {
            FileInfo file = new FileInfo(dipath);
            file.Attributes = FileAttributes.None; // 取消隐藏和系统属性
            File.Delete(dipath);
            ctx.Write($"已删除desktop.ini文件: {Ansi.Sgr(AnsiColor.Cyan)}{dipath}{Ansi.Reset}");
            CurrentEditor.dIContent = new DIContent(); // 清空当前编辑内容
            DirectoryInfo dir = new DirectoryInfo(CurrentEditor.CurrentDirectory);
            dir.Attributes &= ~FileAttributes.ReadOnly; // 取消只读属性
            ctx.Write($"已取消文件夹只读属性: {Ansi.Sgr(AnsiColor.Cyan)}{CurrentEditor.CurrentDirectory}{Ansi.Reset}");
        }
        catch (Exception ex)
        {
            ctx.Error($"删除desktop.ini文件失败: {ex.Message}");
            return false;
        }
        return true;
    }

    static bool Save(CommandContext<DIEState> ctx)
    {
        if (ctx.Args.Count > 4) 
        {
            var warn = """
                命令语法不正确。\n用法: save [--file-only] [--no-system-file] [--no-hidden-file] [--force-ansi-encoding]
                    --file-only: 不设置文件夹为只读 (desktop.ini不会起作用)
                    --no-system-file: 不设置desktop.ini为系统文件
                    --no-hidden-file: 不设置desktop.ini为隐藏文件
                    --force-ansi-encoding: 强制使用ANSI编码保存desktop.ini (默认使用UTF-16 LE)
                """;
            ctx.Warn(warn);
            return true; 
        }
        if (ctx.UserState.CurrentState != DIEModes.Edit)
        {
            ctx.Warn($"当前模式({ctx.UserState.CurrentState.ToString()})不允许保存配置，请先切换到编辑(Edit)模式");
            return true;
        }

        var diContent = CurrentEditor.dIContent;
        // 强制系统文件并隐藏，除非用户指定不设置
        diContent.HiddenFileAttribDisabled = false;
        diContent.SystemFileAttribDisabled = false;
        var isfileonly = false;
        var encoding = SupportingEncodings.UTF16_LE;
        var (options, args) = ParamParserUtil.ParseParamsAndArgs(ctx.Args.ToArray());
        if (args.Count != 0)
        {
            var warn = """
                命令语法不正确。\n用法: save [--file-only|-f] [--no-system-file|-s] [--no-hidden-file|-h] [--force-ansi-encoding|-a]
                    --file-only 或 -f: 不设置文件夹为只读 (desktop.ini不会起作用)
                    --no-system-file 或 -s: 不设置desktop.ini为系统文件
                    --no-hidden-file 或 -h: 不设置desktop.ini为隐藏文件
                    --force-ansi-encoding 或 -a: 强制使用ANSI编码保存desktop.ini (默认使用UTF-16 LE)
                """;
            ctx.Warn(warn);
            return true;
        }
        foreach(var option in options) 
        {
            switch (option.Key)
            {
                case "f":
                case "file-only":
                    ctx.Write("注: 当前参数将不会设置文件夹为只读 (desktop.ini不会起作用) 若要使desktop.ini能够生效，请删除不要使用file-only参数或手动将文件夹设置为只读"
                        , AnsiColor.BrightBlack);
                    isfileonly = true;
                    break;
                case "s":
                case "no-system-file":
                    ctx.Write("注: 当前参数将不会设置desktop.ini为系统文件", AnsiColor.BrightBlack);
                    diContent.SystemFileAttribDisabled = true;
                    break;
                case "h":
                case "no-hidden-file":
                    ctx.Write("注: 当前参数将不会设置desktop.ini为隐藏文件", AnsiColor.BrightBlack);
                    diContent.HiddenFileAttribDisabled = true;
                    break;
                case "a":
                case "force-ansi-encoding":
                    encoding = SupportingEncodings.ANSI;
                    break;
                default:
                    ctx.Warn($"未知选项: {option.Key}");
                    return true;
            }
        }
        var path = CurrentEditor.CurrentDirectory;
        var dipath = Path.Combine(path, "desktop.ini");
        if (string.IsNullOrWhiteSpace(DIGenerator.Generate(diContent)))
        {
            ctx.Write("配置为空，将不会触发保存操作，删除desktop.ini请使用 \"rm\" 命令", AnsiColor.BrightBlack);
            return true;
        }
        try
        {
            if (isfileonly) // 用户设置了 file-only 参数，则手动保存（DIEditor.Core已经在github上了，改源文件不太方便，当时也没有考虑到会写这样的代码）
            {
                var content = DIGenerator.Generate(diContent);
                if (Path.Exists(dipath)) File.SetAttributes(dipath, FileAttributes.None);
                if (encoding == SupportingEncodings.UTF16_LE) File.WriteAllText(dipath, content, Encoding.Unicode);
                else File.WriteAllText(dipath, content, Encoding.GetEncoding(0));
                if (diContent.HiddenFileAttribDisabled != true) (new FileInfo(dipath)).Attributes |= FileAttributes.Hidden;
                if (diContent.SystemFileAttribDisabled != true) (new FileInfo(dipath)).Attributes |= FileAttributes.System;
            }
            else // 使用DISave保存
            {
                // 一定要用path，不是dipath，因为DISave中会加上"\desktop.ini"，否则会出现"D:\demo\desktop.ini\desktop.ini"的错误路径
                DISave.SaveAsDI(path, diContent, encoding);
            }
        } catch (Exception ex)
        {
            ctx.Error($"保存配置失败: {ex.Message}");
            return false;
        }
        ctx.Write($"已保存配置并生成desktop.ini文件: {Ansi.Sgr(AnsiColor.Cyan)}{dipath}{Ansi.Reset}");
        return true;
    }

    static bool SaveAs(CommandContext<DIEState> ctx)
    {
        if (ctx.Args.Count != 1) { ctx.Warn("命令语法不正确。\n用法: saveas <路径>"); return true; }
        if (ctx.UserState.CurrentState != DIEModes.Generate)
        {
            ctx.Warn($"当前模式({ctx.UserState.CurrentState.ToString()})不允许另存为，请先切换到生成(Generate)模式");
            return true;
        }
        var path = Path.Combine(CurrentEditor.CurrentDirectory, ctx.Args[0]);
        try
        {
            string diconstr = DIGenerator.Generate(CurrentEditor.dIContent);
            if (string.IsNullOrWhiteSpace(diconstr))
            {
                ctx.Warn("配置为空，将不会触发保存操作");
                return true;
            }
            File.WriteAllText(path, diconstr, Encoding.Unicode);
        }
        catch (Exception ex)
        {
            ctx.Error($"保存失败: {ex.Message}");
            return false;
        }
        ctx.Write($"已保存为: {Ansi.Sgr(AnsiColor.Cyan)}{path}{Ansi.Reset}");
        return true;
    }

    static bool PrintRaw(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState.Equals(DIEModes.Select))
        {
            ctx.Write("当前desktop.ini内容:", AnsiColor.BrightBlue);
            var dipath = Path.Combine(CurrentEditor.CurrentDirectory, "desktop.ini");
            string cont = "";
            try
            {
                cont = File.ReadAllText(dipath);
            }
            catch (FileNotFoundException ex)
            {
                ctx.Write("(空)", AnsiColor.BrightBlack);
                return true;
            }
            if (string.IsNullOrWhiteSpace(cont)) ctx.Write("(空)", AnsiColor.BrightBlack);
            else ctx.Write(cont);
        } else if (ctx.UserState.CurrentState.Equals(DIEModes.Edit) || ctx.UserState.CurrentState.Equals(DIEModes.Generate))
        {
            ctx.Write("当前desktop.ini内容(编辑后内容,可能未被保存):", AnsiColor.BrightBlue);
            var cont = DIGenerator.Generate(CurrentEditor.dIContent);
            if (string.IsNullOrWhiteSpace(cont)) ctx.Write("(空)", AnsiColor.BrightBlack);
            else ctx.Write(cont);
        }
        return true;
    }

    static bool Print(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState.Equals(DIEModes.Select))
        {
            ctx.Write("当前desktop.ini内容:", AnsiColor.BrightBlue);
            var dipath = Path.Combine(CurrentEditor.CurrentDirectory, "desktop.ini");
            try
            {
                var dicont = new DIParser().Load(dipath);
                string cont = DITableParser.Parse(dicont);
                ctx.Write(cont);
            }
            catch (FileNotFoundException ex)
            {
                ctx.Write("(空)", AnsiColor.BrightBlack);
            }
            return true;
        }
        else if (ctx.UserState.CurrentState.Equals(DIEModes.Edit) || ctx.UserState.CurrentState.Equals(DIEModes.Generate))
        {
            ctx.Write("当前desktop.ini内容(编辑后内容,可能未被保存):", AnsiColor.BrightBlue);
            var cont = DITableParser.Parse(CurrentEditor.dIContent);
            ctx.Write(cont);
        }
        return true;
    }

    static bool Gen(CommandContext<DIEState> ctx)
    {
        if (ctx.UserState.CurrentState == DIEModes.Generate)
        {
            ctx.Warn("当前已经是生成模式");
            return true;
        }
        CurrentEditor.dIContent = new DIContent();
        ctx.UserState.CurrentState = DIEModes.Generate;
        ctx.Write("已切换到生成模式");
        return true;
    }

    static bool Import(CommandContext<DIEState> ctx)
    {
        if (ctx.Args.Count != 1) { ctx.Warn("命令语法不正确。\n用法: import <路径>"); return true; }
        if (ctx.UserState.CurrentState != DIEModes.Edit && ctx.UserState.CurrentState != DIEModes.Generate)
        {
            ctx.Warn($"当前模式({ctx.UserState.CurrentState.ToString()})不允许导入配置，请先切换到编辑(Edit)模式或生成(Generate)模式");
            return true;
        }
        var path = ctx.Args[0];
        try
        {
            var dicont = new DIParser().Load(path);
            CurrentEditor.dIContent = dicont;
        }
        catch (FileNotFoundException ex)
        {
            ctx.Warn($"指定的文件不存在: {Ansi.Sgr(AnsiColor.Cyan)}{path}{Ansi.Reset}");
            return true;
        }
        catch (Exception ex)
        {
            ctx.Error($"导入配置失败: {ex.Message}");
            return false;
        }
        ctx.Write($"已从文件导入配置: {Ansi.Sgr(AnsiColor.Cyan)}{path}{Ansi.Reset}");
        return true;
    }

    static bool Help(CommandContext<DIEState> ctx)
    {
        Console.WriteLine();
        foreach (CommandInfo<DIEState> command in ctx.Registry.Commands)
            Console.WriteLine("  "
                + Ansi.Sgr(AnsiColor.Blue, true) + TextWidth.Pad(command.Usage, 30)
                + Ansi.Sgr(AnsiColor.BrightBlack) + command.Description + Ansi.Reset);

        Console.WriteLine();
        Console.WriteLine(Ansi.Sgr(AnsiColor.BrightBlack)
            + "快捷键  Ctrl+A/E 行首行尾  Ctrl+K/U 删至行尾行首  Ctrl+W 删词  Tab 补全  ↑↓ 历史"
            + Ansi.Reset);
        Console.WriteLine();
        return true;
    }
}
