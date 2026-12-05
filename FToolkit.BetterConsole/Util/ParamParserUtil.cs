namespace FToolkit.BetterConsole.Util
{
    public static class ParamParserUtil
    {
        public static Dictionary<string, string> ParseParams(string[] args)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);

            for (int i = 0; i < args.Length; i++)
            {
                if (!TryGetParamName(args[i], out var name))
                    continue;                       // 散参数或非法选项，跳过

                string value = string.Empty;

                // 先判越界，再判下一个是否像选项，顺序不能反
                if (i + 1 < args.Length && !LooksLikeOption(args[i + 1]))
                {
                    value = args[i + 1];
                    i++;                            // 消费掉这个值
                }

                result[name] = value;
            }

            return result;
        }

        public static (Dictionary<string, string> Options, List<string> Args) ParseParamsAndArgs(string[] args)
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            var rest = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                if (!TryGetParamName(args[i], out var name))
                {
                    rest.Add(args[i]);              // 非法选项或散参数，按顺序收起
                    continue;
                }

                string value = string.Empty;

                if (i + 1 < args.Length && !LooksLikeOption(args[i + 1]))
                {
                    value = args[i + 1];
                    i++;                            // 消费掉这个值，它不进 rest
                }

                options[name] = value;
            }

            return (options, rest);
        }

        // 是不是合法选项？名字是什么？
        static bool TryGetParamName(string arg, out string name)
        {
            name = string.Empty;

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var body = arg[2..];
                if (IsValidLongName(body))
                {
                    name = body;
                    return true;
                }
                return false;
            }

            if (arg.Length == 2 && arg[0] == '-' && char.IsLetter(arg[1]))
            {
                name = arg[1..];
                return true;
            }

            return false;
        }

        // 长选项名字：字母开头，字母数字延续，连字符只能「字母-字母」相邻
        static bool IsValidLongName(string body)
        {
            if (body.Length == 0 || !char.IsLetter(body[0]))
                return false;

            for (int i = 1; i < body.Length; i++)
            {
                if (char.IsLetterOrDigit(body[i]))
                    continue;

                if (body[i] == '-' && i + 1 < body.Length && char.IsLetter(body[i + 1]))
                    continue;

                return false;
            }

            return true;
        }

        static bool LooksLikeOption(string arg)
        {
            if (arg.Length <= 1 || arg[0] != '-') return false;
            // -1、-3.14 这类负数当值处理
            return !(arg.Length > 1 && (char.IsDigit(arg[1]) || arg[1] == '.'));
        }

    }
}
