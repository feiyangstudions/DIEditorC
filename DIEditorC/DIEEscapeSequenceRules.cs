using FToolkit.BetterConsole;

namespace DIEditorC
{
    internal static class DIEEscapeSequenceRules
    {
        public static EscapeSequenceRules Create()
        {
            return EscapeSequenceRules.CreateDefault()
                .Add(';', ";")
                .Add('n', "\n")
                .Add('"', "\"")
                .Add('\'', "'")

                .Default( (ctx) => { return ctx.EscapeSequence; });
        }
    }
}
