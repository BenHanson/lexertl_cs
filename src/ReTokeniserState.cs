// Port of lexertl17 re_tokeniser_state.hpp
using System.Collections.Generic;
using System.Text;

namespace Lexertl
{
    internal sealed class ReTokeniserState
    {
        public readonly string Str;
        public readonly int Start;
        public readonly int End;
        public int Curr;
        public ushort Id;
        public int Flags;
        public readonly int AnyFlags;
        public readonly Stack<int> FlagsStack = new Stack<int>();
        public readonly string? MacroName;
        public int ParenCount;
        public bool InString;

        public ReTokeniserState(string str, int start, ushort id, int flags,
            string? macroName)
        {
            Str = str;
            Start = start;
            End = str.Length;
            Curr = start;
            Id = id;
            Flags = flags;
            AnyFlags = flags & ((int)RegexFlags.DotNotNewline |
                (int)RegexFlags.DotNotCrLf);
            MacroName = macroName;
        }

        /// <summary>Reads the next char; returns true at the end of the regex.</summary>
        public bool Next(out char ch)
        {
            if (Curr >= End)
            {
                ch = '\0';
                return true;
            }

            ch = Str[Curr];
            ++Curr;
            return false;
        }

        public void Increment() => ++Curr;
        public int Index => Curr - Start;
        public bool Eos => Curr >= End;

        /// <summary>Current char (the C++ code relies on a trailing NUL).</summary>
        public char Peek => Curr < End ? Str[Curr] : '\0';

        public char PeekAt(int offset) =>
            Curr + offset < End ? Str[Curr + offset] : '\0';

        public void UnexpectedEnd(StringBuilder ss) => ss.Append("Unexpected end of regex");

        public void Error(StringBuilder ss)
        {
            ss.Append(" in ");

            if (MacroName != null)
            {
                ss.Append("MACRO '").Append(MacroName).Append("'.");
            }
            else
            {
                ss.Append("rule id ").Append(Id).Append('.');
            }
        }
    }
}
