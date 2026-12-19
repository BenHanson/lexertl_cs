// Port of lexertl17 re_tokeniser.hpp
using System;
using System.Text;

namespace Lexertl
{
    internal static class ReTokeniser
    {
        private static LexertlException Fail(ReTokeniserState state, StringBuilder ss)
        {
            state.Error(ss);
            return new LexertlException(ss.ToString());
        }

        private static bool IsWindows => OperatingSystem.IsWindows();

        public static void Next(ReToken lhs, ReTokeniserState state, ReToken token)
        {
            bool eos = state.Next(out char ch);
            bool skipped;

            token.Clear();

            do
            {
                // string begin/end
                while (!eos && ch == '"')
                {
                    state.InString = !state.InString;
                    eos = state.Next(out ch);
                }

                if (eos) break;

                // (?# ...)
                skipped = Comment(ref eos, ref ch, state);

                if (eos) break;

                // skip_ws set
                skipped |= Skip(ref eos, ref ch, state);
            } while (!eos && skipped);

            if (eos)
            {
                if (state.InString)
                {
                    var ss = new StringBuilder();

                    // Pointless returning index if at end of string
                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing '\"')");
                    throw Fail(state, ss);
                }

                if (state.ParenCount != 0)
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing ')')");
                    throw Fail(state, ss);
                }

                token.Type = TokenType.END;
            }
            else
            {
                if (ch == '\\')
                {
                    // Even if we are in a string,
                    // respect escape sequences...
                    token.Type = TokenType.CHARSET;
                    Escape(state, token.Str);
                }
                else if (state.InString)
                {
                    // All other meta characters lose their special meaning
                    // inside a string.
                    token.Type = TokenType.CHARSET;
                    AddChar(ch, state, token.Str);
                }
                else
                {
                    // Not an escape sequence and not inside a string, so
                    // check for meta characters.
                    switch (ch)
                    {
                        case '(':
                            token.Type = TokenType.OPENPAREN;
                            ++state.ParenCount;
                            ReadOptions(state);
                            break;
                        case ')':
                            --state.ParenCount;

                            if (state.ParenCount < 0)
                            {
                                var ss = new StringBuilder();

                                ss.Append("Number of open parenthesis < 0 at index ")
                                    .Append(state.Index - 1);
                                throw Fail(state, ss);
                            }

                            token.Type = TokenType.CLOSEPAREN;

                            if (state.FlagsStack.Count > 0)
                                state.Flags = state.FlagsStack.Pop();

                            break;
                        case '?':
                            if (!state.Eos && state.Peek == '?')
                            {
                                token.Type = TokenType.AOPT;
                                state.Increment();
                            }
                            else
                            {
                                token.Type = TokenType.OPT;
                            }

                            break;
                        case '*':
                            if (!state.Eos && state.Peek == '?')
                            {
                                token.Type = TokenType.AZEROORMORE;
                                state.Increment();
                            }
                            else
                            {
                                token.Type = TokenType.ZEROORMORE;
                            }

                            break;
                        case '+':
                            if (!state.Eos && state.Peek == '?')
                            {
                                token.Type = TokenType.AONEORMORE;
                                state.Increment();
                            }
                            else
                            {
                                token.Type = TokenType.ONEORMORE;
                            }

                            break;
                        case '{':
                            OpenCurly(lhs, state, token);
                            break;
                        case '|':
                            token.Type = TokenType.OR;
                            break;
                        case '^':
                            if (state.Curr - 1 == state.Start)
                            {
                                token.Type = TokenType.BOL;
                            }
                            else
                            {
                                token.Type = TokenType.CHARSET;
                                token.Str.Insert(new CharRange(ch, ch));
                            }

                            break;
                        case '$':
                            if (state.Curr == state.End)
                            {
                                token.Type = TokenType.EOL;
                            }
                            else
                            {
                                token.Type = TokenType.CHARSET;
                                token.Str.Insert(new CharRange(ch, ch));
                            }

                            break;
                        case '.':
                            token.Type = TokenType.CHARSET;

                            // Prioritise dot_not_cr_lf in case
                            // dot_not_newline also set,
                            // as dot_not_cr_lf is a superset.
                            if ((state.Flags & (int)RegexFlags.DotNotCrLf) != 0)
                            {
                                token.Str.Insert(new CharRange('\n', '\n'));
                                token.Str.Insert(new CharRange('\r', '\r'));
                            }
                            else if ((state.Flags & (int)RegexFlags.DotNotNewline) != 0)
                            {
                                token.Str.Insert(new CharRange('\n', '\n'));
                            }

                            token.Str.Negate();
                            break;
                        case '[':
                            token.Type = TokenType.CHARSET;
                            ReTokeniserHelper.Charset(state, token.Str);
                            break;
                        case '/':
                        {
                            var ss = new StringBuilder();

                            ss.Append("Lookahead ('/') is not supported yet");
                            throw Fail(state, ss);
                        }
                        default:
                            token.Type = TokenType.CHARSET;
                            AddChar(ch, state, token.Str);
                            break;
                    }
                }
            }
        }

        private static bool Comment(ref bool eos, ref char ch, ReTokeniserState state)
        {
            bool skipped = false;

            if (!state.InString && ch == '(' && !state.Eos &&
                state.Peek == '?' && state.Curr + 1 < state.End &&
                state.Str[state.Curr + 1] == '#')
            {
                int parenCount = 1;

                state.Increment();
                state.Increment();

                do
                {
                    eos = state.Next(out ch);

                    if (ch == '(')
                        ++parenCount;
                    else if (ch == ')')
                        --parenCount;
                } while (!eos && !(ch == ')' && parenCount == 0));

                if (eos)
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (unterminated comment)");
                    throw Fail(state, ss);
                }
                else
                {
                    eos = state.Next(out ch);
                }

                skipped = true;
            }

            return skipped;
        }

        private static bool Skip(ref bool eos, ref char ch, ReTokeniserState state)
        {
            bool skipped = false;

            if ((state.Flags & (int)RegexFlags.SkipWs) != 0 && !state.InString)
            {
                bool cComment;
                bool skipWs;

                do
                {
                    cComment = ch == '/' && !state.Eos && state.Peek == '*';
                    skipWs = !cComment && (ch == ' ' || ch == '\t' ||
                        ch == '\n' || ch == '\r' || ch == '\f' || ch == '\v');

                    if (cComment)
                    {
                        state.Increment();
                        eos = state.Next(out ch);

                        while (!eos && !(ch == '*' && !state.Eos &&
                            state.Peek == '/'))
                        {
                            eos = state.Next(out ch);
                        }

                        if (eos)
                        {
                            var ss = new StringBuilder();

                            state.UnexpectedEnd(ss);
                            ss.Append(" (unterminated C style comment)");
                            throw Fail(state, ss);
                        }
                        else
                        {
                            state.Increment();
                            eos = state.Next(out ch);
                        }

                        skipped = true;
                    }
                    else if (skipWs)
                    {
                        eos = state.Next(out ch);
                        skipped = true;
                    }
                } while (!eos && (cComment || skipWs));
            }

            return skipped;
        }

        private static void ReadOptions(ReTokeniserState state)
        {
            if (!state.Eos && state.Peek == '?')
            {
                bool negate = false;

                state.Increment();
                bool eos = state.Next(out char ch);
                state.FlagsStack.Push(state.Flags);

                while (!eos && ch != ':')
                {
                    switch (ch)
                    {
                        case '-':
                            negate = !negate;
                            break;
                        case 'i':
                            if (negate)
                                state.Flags &= ~(int)RegexFlags.Icase;
                            else
                                state.Flags |= (int)RegexFlags.Icase;

                            negate = false;
                            break;
                        case 's':
                            if (negate)
                            {
                                if (state.AnyFlags != 0)
                                    state.Flags |= state.AnyFlags;
                                else if (IsWindows)
                                    state.Flags |= (int)RegexFlags.DotNotCrLf;
                                else
                                    state.Flags |= (int)RegexFlags.DotNotNewline;
                            }
                            else
                            {
                                state.Flags &= ~((int)RegexFlags.DotNotCrLf |
                                    (int)RegexFlags.DotNotNewline);
                            }

                            negate = false;
                            break;
                        case 'x':
                            if (negate)
                                state.Flags &= ~(int)RegexFlags.SkipWs;
                            else
                                state.Flags |= (int)RegexFlags.SkipWs;

                            negate = false;
                            break;
                        default:
                        {
                            var ss = new StringBuilder();

                            ss.Append("Unknown option at index ").Append(state.Index - 1);
                            throw Fail(state, ss);
                        }
                    }

                    eos = state.Next(out ch);
                }

                // End of string handler will handle early termination
            }
            else if (state.FlagsStack.Count > 0)
            {
                state.FlagsStack.Push(state.Flags);
            }
        }

        private static void Escape(ReTokeniserState state, StringToken token)
        {
            int ch = 0;
            string? str = ReTokeniserHelper.EscapeSequence(state, ref ch);

            if (str != null)
            {
                var state2 = new ReTokeniserState(str, 1, state.Id, state.Flags, null);

                ReTokeniserHelper.Charset(state2, token);
            }
            else
            {
                AddChar(ch, state, token);
            }
        }

        private static void AddChar(int ch, ReTokeniserState state, StringToken token)
        {
            var range = new CharRange(ch, ch);

            token.Insert(range);

            if ((state.Flags & (int)RegexFlags.Icase) != 0)
            {
                var folded = new StringToken();

                ReTokeniserHelper.Fold(range, folded);

                if (!folded.Empty)
                    token.Insert(folded);
            }
        }

        private static void OpenCurly(ReToken lhs, ReTokeniserState state, ReToken token)
        {
            if (state.Eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" (missing '}')");
                throw Fail(state, ss);
            }
            else if (state.Peek == '-' || state.Peek == '+')
            {
                if (lhs.Type != TokenType.CHARSET)
                {
                    var ss = new StringBuilder();

                    ss.Append("CHARSET must precede {").Append(state.Str, state.Curr,
                        state.End - state.Curr).Append("} at index ")
                        .Append(state.Index - 1);
                    throw Fail(state, ss);
                }

                state.Next(out char ch);
                token.Type = TokenType.DIFF;
                token.Extra = ch.ToString();

                if (state.Next(out ch))
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing '}')");
                    throw Fail(state, ss);
                }

                if (ch != '}')
                {
                    var ss = new StringBuilder();

                    ss.Append("Missing '}' at index ").Append(state.Index - 1);
                    throw Fail(state, ss);
                }
            }
            else if (state.Peek >= '0' && state.Peek <= '9')
            {
                RepeatN(state, token);
            }
            else
            {
                Macro(state, token);
            }
        }

        // SYNTAX:
        //   {n[,[n]]}
        // SEMANTIC RULES:
        //   {0} - INVALID (throw exception)
        //   {0,} = *
        //   {0,0} - INVALID (throw exception)
        //   {0,1} = ?
        //   {1,} = +
        //   {min,max} where min == max - {min}
        //   {min,max} where max < min - INVALID (throw exception)
        private static void RepeatN(ReTokeniserState state, ReToken token)
        {
            bool eos = state.Next(out char ch);
            long min = 0;
            long max = 0;
            var extra = new StringBuilder();

            while (!eos && ch >= '0' && ch <= '9')
            {
                min *= 10;
                min += ch - '0';
                extra.Append(ch);
                eos = state.Next(out ch);
            }

            if (eos)
            {
                var ss = new StringBuilder();

                state.UnexpectedEnd(ss);
                ss.Append(" (missing repeat terminator '}')");
                throw Fail(state, ss);
            }

            bool minMax = false;
            bool repeatN = true;

            if (ch == ',')
            {
                extra.Append(ch);
                eos = state.Next(out ch);

                if (eos)
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing repeat terminator '}')");
                    throw Fail(state, ss);
                }

                if (ch == '}')
                {
                    // Small optimisation: Check for '*' equivalency.
                    if (min == 0)
                    {
                        token.Type = TokenType.ZEROORMORE;
                        repeatN = false;
                    }
                    // Small optimisation: Check for '+' equivalency.
                    else if (min == 1)
                    {
                        token.Type = TokenType.ONEORMORE;
                        repeatN = false;
                    }
                }
                else
                {
                    if (ch < '0' || ch > '9')
                    {
                        var ss = new StringBuilder();

                        ss.Append("Missing repeat terminator '}' at index ")
                            .Append(state.Index - 1);
                        throw Fail(state, ss);
                    }

                    minMax = true;

                    do
                    {
                        max *= 10;
                        max += ch - '0';
                        extra.Append(ch);
                        eos = state.Next(out ch);
                    } while (!eos && ch >= '0' && ch <= '9');

                    if (eos)
                    {
                        var ss = new StringBuilder();

                        state.UnexpectedEnd(ss);
                        ss.Append(" (missing repeat terminator '}')");
                        throw Fail(state, ss);
                    }

                    // Small optimisation: Check for '?' equivalency.
                    if (min == 0 && max == 1)
                    {
                        token.Type = TokenType.OPT;
                        repeatN = false;
                    }
                    // Small optimisation: if min == max, then min.
                    else if (min == max)
                    {
                        string s = extra.ToString();

                        extra.Clear();
                        extra.Append(s, 0, s.IndexOf(','));
                        minMax = false;
                        max = 0;
                    }
                }
            }

            token.Extra = extra.ToString();

            if (ch != '}')
            {
                var ss = new StringBuilder();

                ss.Append("Missing repeat terminator '}' at index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }

            if (repeatN)
            {
                // SEMANTIC VALIDATION follows:
                // NOTE: {0,} has already become *
                // therefore we don't check for a comma.
                if (min == 0 && max == 0)
                {
                    var ss = new StringBuilder();

                    ss.Append("Cannot have exactly zero repeats preceding index ")
                        .Append(state.Index);
                    throw Fail(state, ss);
                }

                if (minMax && max < min)
                {
                    var ss = new StringBuilder();

                    ss.Append("Max less than min preceding index ").Append(state.Index);
                    throw Fail(state, ss);
                }

                if (!state.Eos && state.Peek == '?')
                {
                    token.Type = TokenType.AREPEATN;
                    state.Increment();
                }
                else
                {
                    token.Type = TokenType.REPEATN;
                }
            }
            else if (token.Type == TokenType.ZEROORMORE)
            {
                if (!state.Eos && state.Peek == '?')
                {
                    token.Type = TokenType.AZEROORMORE;
                    state.Increment();
                }
            }
            else if (token.Type == TokenType.ONEORMORE)
            {
                if (!state.Eos && state.Peek == '?')
                {
                    token.Type = TokenType.AONEORMORE;
                    state.Increment();
                }
            }
            else if (token.Type == TokenType.OPT)
            {
                if (!state.Eos && state.Peek == '?')
                {
                    token.Type = TokenType.AOPT;
                    state.Increment();
                }
            }
        }

        private static void Macro(ReTokeniserState state, ReToken token)
        {
            state.Next(out char ch);

            if (ch != '_' && !(ch >= 'A' && ch <= 'Z') && !(ch >= 'a' && ch <= 'z'))
            {
                var ss = new StringBuilder();

                ss.Append("Invalid MACRO name at index ").Append(state.Index - 1);
                throw Fail(state, ss);
            }

            var name = new StringBuilder();

            do
            {
                name.Append(ch);

                if (state.Next(out ch))
                {
                    var ss = new StringBuilder();

                    state.UnexpectedEnd(ss);
                    ss.Append(" (missing MACRO name terminator '}')");
                    throw Fail(state, ss);
                }
            } while (ch == '_' || ch == '-' || (ch >= 'A' && ch <= 'Z') ||
                (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'));

            token.Extra = name.ToString();

            if (ch != '}')
            {
                var ss = new StringBuilder();

                ss.Append("Missing MACRO name terminator '}' at index ")
                    .Append(state.Index - 1);
                throw Fail(state, ss);
            }

            token.Type = TokenType.MACRO;
        }
    }
}
