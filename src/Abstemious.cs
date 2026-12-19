// Port of lexertl17 abstemious.hpp (pruning of trailing non-greedy operators)
using System.Collections.Generic;

namespace Lexertl
{
    internal static class Abstemious
    {
        public static void Prune(List<ReToken> tokens, List<int> indexes)
        {
            while (indexes.Count > 0)
            {
                int start = indexes[indexes.Count - 1];
                int idx = start;

                if (IsEnd(tokens, idx))
                {
                    ReToken op = tokens[idx];

                    switch (op.Type)
                    {
                        case TokenType.AOPT:
                        case TokenType.AZEROORMORE:
                            RemoveSequence(tokens, ref start, ref idx);
                            break;
                        case TokenType.AONEORMORE:
                            tokens.RemoveAt(idx);
                            break;
                        case TokenType.AREPEATN:
                            op.Type = TokenType.REPEATN;

                            {
                                int comma = op.Extra.IndexOf(',');

                                op.Extra = comma < 0 ? op.Extra : op.Extra.Substring(0, comma);
                            }

                            // All chars are the same and the first is '0'
                            if (AllSame(op.Extra) && op.Extra[0] == '0')
                                RemoveSequence(tokens, ref start, ref idx);

                            break;
                    }
                }

                indexes.RemoveAt(indexes.Count - 1);

                while (indexes.Count > 0)
                {
                    int back = indexes[indexes.Count - 1];

                    if (back >= start && back <= idx)
                        indexes.RemoveAt(indexes.Count - 1);
                    else
                        break;
                }
            }
        }

        private static bool AllSame(string s)
        {
            for (int i = 1; i < s.Length; ++i)
                if (s[i] != s[0]) return false;

            return true;
        }

        private static bool IsEnd(List<ReToken> tokens, int start)
        {
            for (int idx = start + 1, size = tokens.Count; idx < size;)
            {
                ReToken token = tokens[idx];

                switch (token.Type)
                {
                    case TokenType.OR:
                        idx = EndBlock(tokens, idx);
                        break;
                    case TokenType.CLOSEPAREN:
                        ++idx;

                        // An optional group still ends the match, e.g. the
                        // "(...)?" left behind by DropEmptyAlternative().
                        if (idx < size && tokens[idx].Type == TokenType.OPT)
                            ++idx;

                        break;
                    case TokenType.END:
                        return true;
                    default:
                        return false;
                }
            }

            return true;
        }

        private static int EndBlock(List<ReToken> tokens, int start)
        {
            int idx = start + 1;
            int parens = 0;

            for (int size = tokens.Count; idx < size; ++idx)
            {
                ReToken token = tokens[idx];

                switch (token.Type)
                {
                    case TokenType.OR:
                        if (parens == 0)
                            return idx;

                        break;
                    case TokenType.OPENPAREN:
                        ++parens;
                        break;
                    case TokenType.CLOSEPAREN:
                        if (parens == 0)
                            return idx;

                        --parens;
                        break;
                    case TokenType.END:
                        return idx;
                }
            }

            return idx;
        }

        private static void RemoveSequence(List<ReToken> tokens, ref int start, ref int idx)
        {
            int iter = idx - 1;

            if (tokens[iter].Type == TokenType.CLOSEPAREN)
            {
                // Find beginning of block
                int parens = 1;

                do
                {
                    --iter;

                    switch (tokens[iter].Type)
                    {
                        case TokenType.OPENPAREN:
                            --parens;
                            break;
                        case TokenType.CLOSEPAREN:
                            ++parens;
                            break;
                    }
                } while (parens != 0);
            }

            start = iter;

            // This simplistic approach works, because we know there can't be
            // a trailing greedy operator following a close paren as we
            // wouldn't even be in this function in that case.
            // A trailing abstemious operator would have already had its block
            // removed.
            while (tokens[start - 1].Type == TokenType.OPENPAREN &&
                tokens[idx + 1].Type == TokenType.CLOSEPAREN)
            {
                --start;
                --iter;
                ++idx;

                // Remove the group's optional marker too (if any)
                if (tokens[idx + 1].Type == TokenType.OPT)
                    ++idx;
            }

            tokens.RemoveRange(iter, idx + 1 - iter);
            DropEmptyAlternative(tokens, iter);
        }

        // pos is the index of the first token after the sequence that was
        // just erased.
        // If the erased sequence was a whole alternative, remove the
        // alternative (and its '|'). Inside a group the lazy path matched
        // nothing, which is still a valid match, so the group becomes
        // optional: "x(a*?|b)" -> "x(b)?".
        private static void DropEmptyAlternative(List<ReToken> tokens, int pos)
        {
            TokenType prev = tokens[pos - 1].Type;
            TokenType next = tokens[pos].Type;
            bool starts = prev == TokenType.BEGIN || prev == TokenType.OPENPAREN ||
                prev == TokenType.OR;
            bool ends = next == TokenType.OR || next == TokenType.CLOSEPAREN ||
                next == TokenType.END;

            // The alternative still has content, e.g. "xa*?|b" -> "x|b"
            if (!starts || !ends)
                return;

            if (next == TokenType.OR)
                tokens.RemoveAt(pos);
            else if (prev == TokenType.OR)
                tokens.RemoveAt(--pos);
            else
                return; // Nothing but BEGIN/END left

            // pos is now the first token after the dropped alternative.
            // Find the close paren of the enclosing group (if any).
            int parens = 0;

            for (int size = tokens.Count; pos < size; ++pos)
            {
                switch (tokens[pos].Type)
                {
                    case TokenType.OPENPAREN:
                        ++parens;
                        break;
                    case TokenType.CLOSEPAREN:
                        if (parens == 0)
                        {
                            // A trailing group has no quantifier, so any '?'
                            // here was added by an earlier call.
                            if (tokens[pos + 1].Type != TokenType.OPT)
                                tokens.Insert(pos + 1, new ReToken(TokenType.OPT));

                            return;
                        }

                        --parens;
                        break;
                }
            }

            // Top level: an empty alternative is simply dropped.
        }
    }
}
