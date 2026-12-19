// Port of lexertl17 re_tokeniser_helper.hpp (16 bit character version:
// a C# char is a UTF-16 code unit, like wchar_t on Windows).
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Lexertl
{
    internal static class ReTokeniserHelper
    {
        private const int MaxVal = StringToken.CharMax;

        private static LexertlException Fail(ReTokeniserState state, StringBuilder ss)
        {
            state.Error(ss);
            return new LexertlException(ss.ToString());
        }

        // Returns a charset regex string such as "[0-9]" when the escape
        // is a charset shortcut, otherwise null and ch holds the character.
        public static string? EscapeSequence(ReTokeniserState state, ref int ch)
        {
            if (state.Eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following '\\'");
                throw Fail(state, ss);
            }

            string? str = CharsetShortcut(state);

            if (str != null)
                state.Increment();
            else
                ch = Chr(state);

            return str;
        }

        // This function can call itself.
        public static void Charset(ReTokeniserState state, StringToken token)
        {
            bool negated;
            bool eos = state.Next(out char ch);

            if (eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following '['");
                throw Fail(state, ss);
            }

            negated = ch == '^';

            if (negated)
            {
                eos = state.Next(out ch);

                if (eos)
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" following '^'");
                    throw Fail(state, ss);
                }
            }

            bool chset = false;
            int prev = 0;

            do
            {
                if (ch == '\\')
                {
                    string? str = EscapeSequence(state, ref prev);

                    if (str != null)
                    {
                        var tempState = new ReTokeniserState(str, 1, state.Id,
                            state.Flags, null);
                        var tempToken = new StringToken();

                        Charset(tempState, tempToken);
                        token.Insert(tempToken);
                    }
                }
                else if (ch == '[' && !state.Eos && state.Peek == ':')
                {
                    state.Increment();
                    Posix(state, token);
                    chset = true;
                }
                else
                {
                    chset = false;
                    prev = ch;
                }

                eos = state.Next(out ch);

                // Covers preceding if, else if and else
                if (eos)
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing ']')");
                    throw Fail(state, ss);
                }

                if (ch == '-' && state.Peek != ']')
                {
                    CharsetRange(chset, state, ref eos, ref ch, prev, token);
                }
                else if (!chset)
                {
                    var range = new CharRange(prev, prev);

                    token.Insert(range);

                    if ((state.Flags & (int)RegexFlags.Icase) != 0)
                    {
                        var folded = new StringToken();

                        Fold(range, folded);

                        if (!folded.Empty)
                            token.Insert(folded);
                    }
                }
            } while (ch != ']');

            if (negated)
                token.Negate();

            if (token.Empty)
            {
                var ss = new StringBuilder();

                ss.Append("Empty charset not allowed preceding index ")
                    .Append(state.Index);
                throw Fail(state, ss);
            }
        }

        // 16 bit case folding using the generated Unicode table.
        public static void Fold(CharRange range, StringToken output)
        {
            int[] t = FoldTable.Fold2;

            for (int i = 0; i + 3 < t.Length; i += 4)
            {
                int fromFirst = t[i];
                int fromSecond = t[i + 1];
                int toFirst = t[i + 2];
                int toSecond = t[i + 3];

                if (fromFirst == 0) break;
                if (range.Second < fromFirst) break;

                if (range.First >= fromFirst && range.First <= fromSecond)
                {
                    if (toFirst <= toSecond)
                    {
                        int first = toFirst + (range.First - fromFirst);

                        output.Insert(new CharRange(first,
                            range.Second > fromSecond ? toSecond :
                            toFirst + (range.Second - fromFirst)));
                    }
                    else
                    {
                        int first = toSecond + (range.First - fromFirst);

                        output.Insert(new CharRange(first,
                            range.Second > fromSecond ? toFirst :
                            toSecond + (range.Second - fromFirst)));
                    }
                }
                else if (range.Second >= fromFirst && range.Second <= fromSecond)
                {
                    if (toFirst <= toSecond)
                    {
                        int second = toFirst + (range.Second - fromFirst);

                        output.Insert(new CharRange(toFirst, second));
                    }
                    else
                    {
                        int second = toSecond + (range.Second - fromFirst);

                        output.Insert(new CharRange(toSecond, second));
                    }
                }
                // Either range fully encompasses from range or not at all.
                else if (fromFirst >= range.First && fromFirst <= range.Second)
                {
                    if (toFirst <= toSecond)
                        output.Insert(new CharRange(toFirst, toSecond));
                    else
                        output.Insert(new CharRange(toSecond, toFirst));
                }
            }
        }

        public static int Chr(ReTokeniserState state)
        {
            int ch;

            // eos has already been checked for.
            switch (state.Peek)
            {
                case '0':
                case '1':
                case '2':
                case '3':
                case '4':
                case '5':
                case '6':
                case '7':
                    ch = DecodeOctal(state);
                    break;
                case 'a':
                    ch = '\a';
                    state.Increment();
                    break;
                case 'b':
                    ch = '\b';
                    state.Increment();
                    break;
                case 'c':
                    ch = DecodeControlChar(state);
                    break;
                case 'e':
                    ch = 27;
                    state.Increment();
                    break;
                case 'f':
                    ch = '\f';
                    state.Increment();
                    break;
                case 'n':
                    ch = '\n';
                    state.Increment();
                    break;
                case 'r':
                    ch = '\r';
                    state.Increment();
                    break;
                case 't':
                    ch = '\t';
                    state.Increment();
                    break;
                case 'v':
                    ch = '\v';
                    state.Increment();
                    break;
                case 'x':
                    ch = DecodeHex(state);
                    break;
                default:
                    ch = state.Peek;
                    state.Increment();
                    break;
            }

            return ch;
        }

        // ---------------------------------------------------------------
        // POSIX charsets: [[:alpha:]] etc.
        // ---------------------------------------------------------------
        private static readonly string[] PosixNames =
        {
            "alnum", "alpha", "blank", "cntrl", "digit", "graph", "lower",
            "print", "punct", "space", "upper", "xdigit"
        };

        private static string PosixCharset(string name)
        {
            switch (name)
            {
                case "alnum": return @"[\p{Ll}\p{Lu}\p{Nd}]";
                case "alpha": return @"[\p{Ll}\p{Lu}]";
                case "blank": return "[\\p{Zs}\t]";
                case "cntrl": return @"[\p{Cc}]";
                case "digit": return @"[\p{Nd}]";
                case "graph": return @"[^\p{Z}\p{C}]";
                case "lower": return @"[\p{Ll}]";
                // (sic) this is what the C++ library does for wide chars
                case "print": return @"[\p{C}]";
                case "punct": return @"[\p{P}\p{S}]";
                case "space": return "[\\p{Z}\t\r\n\v\f]";
                case "upper": return @"[\p{Lu}]";
                default: return "[0-9A-Fa-f]"; // xdigit
            }
        }

        private static void Posix(ReTokeniserState state, StringToken token)
        {
            bool negate = false;

            if (!state.Eos && state.Peek == '^')
            {
                negate = true;
                state.Increment();
            }

            if (state.Eos)
            {
                UnterminatedPosix(state);
                return;
            }

            // Find the keyword that matches (mirrors the char by char
            // matching of the C++ code, including where an error is reported).
            string? matched = null;
            int bestPrefix = 0;
            bool firstCharKnown = false;

            foreach (string name in PosixNames)
            {
                if (name[0] != state.Peek) continue;

                firstCharKnown = true;

                if (string.CompareOrdinal(state.Str, state.Curr, name, 0,
                    name.Length) == 0)
                {
                    matched = name;
                    break;
                }

                int n = 1;

                while (n < name.Length && state.Curr + n < state.End &&
                    state.Str[state.Curr + n] == name[n])
                    ++n;

                if (n > bestPrefix) bestPrefix = n;
            }

            if (matched == null)
            {
                if (firstCharKnown)
                    state.Curr += bestPrefix;

                UnknownPosix(state);
                return;
            }

            state.Curr += matched.Length;
            CheckPosixTermination(state);
            InsertCharset(PosixCharset(matched), state, token, negate);
        }

        private static void CheckPosixTermination(ReTokeniserState state)
        {
            if (state.Eos)
                UnterminatedPosix(state);

            if (state.Peek != ':')
            {
                var ss = new StringBuilder();

                ss.Append("Missing ':' at index ").Append(state.Index);
                throw Fail(state, ss);
            }

            state.Increment();

            if (state.Eos)
                UnterminatedPosix(state);

            if (state.Peek != ']')
            {
                var ss = new StringBuilder();

                ss.Append("Missing ']' at index ").Append(state.Index);
                throw Fail(state, ss);
            }

            state.Increment();
        }

        private static void UnterminatedPosix(ReTokeniserState state)
        {
            var ss = new StringBuilder();

            state.UnexpectedEnd(ss);
            ss.Append(" (unterminated POSIX charset)");
            throw Fail(state, ss);
        }

        private static void UnknownPosix(ReTokeniserState state)
        {
            var ss = new StringBuilder();

            ss.Append("Unknown POSIX charset at index ").Append(state.Index);
            throw Fail(state, ss);
        }

        private static void InsertCharset(string str, ReTokeniserState state,
            StringToken token, bool negate)
        {
            var tempState = new ReTokeniserState(str, 1, state.Id, state.Flags, null);
            var tempToken = new StringToken();

            Charset(tempState, tempToken);

            if (negate)
                tempToken.Negate();

            token.Insert(tempToken);
        }

        private static string? CharsetShortcut(ReTokeniserState state)
        {
            switch (state.Peek)
            {
                case 'd':
                    return "[0-9]";
                case 'D':
                    return "[^0-9]";
                case 'p':
                    return UnicodeEscape(state);
                case 's':
                    return "[ \t\n\r\f\v]";
                case 'S':
                    return "[^ \t\n\r\f\v]";
                case 'w':
                    return "[_0-9A-Za-z]";
                case 'W':
                    return "[^_0-9A-Za-z]";
                default:
                    return null;
            }
        }

        // Unicode property tables are written with code points up to
        // 0x10ffff. A UTF-16 char cannot represent those, so ranges are
        // clipped to the BMP (the C++ version rejects them for wchar_t).
        private static readonly Regex HexRange = new Regex(
            @"\\x([0-9a-fA-F]+)(?:-\\x([0-9a-fA-F]+))?", RegexOptions.Compiled);

        private static string ClipToBmp(string charset)
        {
            if (charset.IndexOf("\\x", StringComparison.Ordinal) < 0)
                return charset;

            return HexRange.Replace(charset, m =>
            {
                long first = Convert.ToInt64(m.Groups[1].Value, 16);

                if (first > MaxVal)
                    return string.Empty;

                if (m.Groups[2].Success)
                {
                    long second = Convert.ToInt64(m.Groups[2].Value, 16);

                    if (second > MaxVal)
                        return "\\x" + m.Groups[1].Value + "-\\xffff";
                }

                return m.Value;
            });
        }

        private static string UnicodeEscape(ReTokeniserState state)
        {
            state.Increment();

            if (state.Eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following \\p");
                throw Fail(state, ss);
            }

            if (state.Peek != '{')
            {
                var ss = new StringBuilder();

                ss.Append("Missing '{' following \\p at index ").Append(state.Index);
                throw Fail(state, ss);
            }

            state.Increment();

            if (state.Eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following \\p{");
                throw Fail(state, ss);
            }

            int start = state.Curr;
            int idx = state.Index;

            do
            {
                state.Increment();
            } while (!state.Eos && state.Peek != '}');

            if (state.Eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following \\p{");
                throw Fail(state, ss);
            }

            string name = state.Str.Substring(start, state.Curr - start);

            if (UnicodeTables.Properties.TryGetValue(name, out string? charset))
            {
                string clipped = ClipToBmp(charset);

                if (clipped.Length == 2) // "[]" - nothing left
                {
                    var ss = new StringBuilder();

                    ss.Append("\\p{").Append(name).Append("} contains only " +
                        "characters outside the Basic Multilingual Plane, " +
                        "which cannot be represented by a 16 bit char, at index ")
                        .Append(idx);
                    throw Fail(state, ss);
                }

                return clipped;
            }

            var err = new StringBuilder();

            err.Append("Syntax error following \\p{ at index ").Append(idx);
            throw Fail(state, err);
        }

        private static int DecodeOctal(ReTokeniserState state)
        {
            long oct = 0;
            char ch = state.Peek;
            int count = 3;
            bool eos;

            for (;;)
            {
                oct *= 8;
                oct += ch - '0';
                --count;
                state.Increment();
                eos = state.Eos;

                if (count == 0 || eos) break;

                ch = state.Peek;

                // Don't consume invalid chars!
                if (ch < '0' || ch > '7')
                    break;
            }

            if (oct > MaxVal)
            {
                var ss = new StringBuilder();

                ss.Append("Escape \\").Append(Convert.ToString(oct, 8))
                    .Append(" is too big for the state machine char type ")
                    .Append("preceding index ").Append(state.Index);
                throw Fail(state, ss);
            }

            return (int)oct;
        }

        private static int DecodeControlChar(ReTokeniserState state)
        {
            // Skip over 'c'
            state.Increment();

            if (state.Next(out char ch))
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following \\c");
                throw Fail(state, ss);
            }

            if (ch >= 'a' && ch <= 'z')
            {
                ch = (char)(ch - ('a' - 1));
            }
            else if (ch >= 'A' && ch <= 'Z')
            {
                ch = (char)(ch - ('A' - 1));
            }
            else if (ch == '@')
            {
                // Apparently...
                ch = (char)0;
            }
            else
            {
                var ss = new StringBuilder();

                ss.Append("Invalid control char at index ").Append(state.Index - 1);
                throw Fail(state, ss);
            }

            return ch;
        }

        private static bool IsHex(char ch) =>
            (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') ||
            (ch >= 'A' && ch <= 'F');

        private static int DecodeHex(ReTokeniserState state)
        {
            // Skip over 'x'
            state.Increment();

            bool eos = state.Next(out char ch);

            if (eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following \\x");
                throw Fail(state, ss);
            }

            if (!IsHex(ch))
            {
                var ss = new StringBuilder();

                ss.Append("Illegal char following \\x at index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }

            long hex = 0;

            do
            {
                hex *= 16;

                if (ch >= '0' && ch <= '9')
                    hex += ch - '0';
                else if (ch >= 'a' && ch <= 'f')
                    hex += 10 + (ch - 'a');
                else
                    hex += 10 + (ch - 'A');

                if (hex > 0x10ffff)
                {
                    var ss = new StringBuilder();

                    ss.Append("Escape \\x").Append(hex.ToString("x"))
                        .Append(" exceeds maximum value 0x10ffff preceding index ")
                        .Append(state.Index);
                    throw Fail(state, ss);
                }

                eos = state.Eos;

                if (!eos)
                {
                    ch = state.Peek;

                    // Don't consume invalid chars!
                    if (IsHex(ch))
                        state.Increment();
                    else
                        eos = true;
                }
            } while (!eos);

            if (hex > MaxVal)
            {
                var ss = new StringBuilder();

                ss.Append("Escape \\x").Append(hex.ToString("x"))
                    .Append(" is too big for the state machine char type ")
                    .Append("preceding index ").Append(state.Index);
                throw Fail(state, ss);
            }

            return (int)hex;
        }

        private static void CharsetRange(bool chset, ReTokeniserState state,
            ref bool eos, ref char ch, int prev, StringToken chars)
        {
            if (chset)
            {
                var ss = new StringBuilder();

                ss.Append("Charset cannot form start of range preceding index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }

            eos = state.Next(out ch);

            if (eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" following '-'");
                throw Fail(state, ss);
            }

            int curr = 0;

            if (ch == '\\')
            {
                if (EscapeSequence(state, ref curr) != null)
                {
                    var ss = new StringBuilder();

                    ss.Append("Charset cannot form end of range preceding index ")
                        .Append(state.Index);
                    throw Fail(state, ss);
                }
            }
            else if (ch == '[' && !state.Eos && state.Peek == ':')
            {
                var ss = new StringBuilder();

                ss.Append("POSIX char class cannot form end of range at index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }
            else
            {
                curr = ch;
            }

            eos = state.Next(out ch);

            // Covers preceding if and else
            if (eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" (missing ']')");
                throw Fail(state, ss);
            }

            // Semantic check
            if (curr < prev)
            {
                var ss = new StringBuilder();

                ss.Append("Max less than Min in charset range preceding index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }

            // Even though ranges are used now, we still need to consider
            // each character if icase is set.
            if ((state.Flags & (int)RegexFlags.Icase) != 0)
            {
                var range = new CharRange(prev, curr);
                var folded = new StringToken();

                chars.Insert(range);
                Fold(range, folded);

                if (!folded.Empty)
                    chars.Insert(folded);
            }
            else
            {
                chars.Insert(new CharRange(prev, curr));
            }
        }
    }
}
