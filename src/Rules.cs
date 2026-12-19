// Port of lexertl17 rules.hpp
using System;
using System.Collections.Generic;
using System.Text;

namespace Lexertl
{
    /// <summary>
    /// A set of lexer rules (regex, id) grouped by lexer start state.
    /// The id type is <see cref="ushort"/> (the default of the C++ library).
    /// </summary>
    public class Rules
    {
        private SortedDictionary<string, ushort> _statemap = new SortedDictionary<string, ushort>(StringComparer.Ordinal);
        private Dictionary<string, List<ReToken>> _macroMap = new Dictionary<string, List<ReToken>>();
        private List<List<List<ReToken>>> _regexes = new List<List<List<ReToken>>>();
        private List<List<string>> _regexStrings = new List<List<string>>();
        private List<ushort> _features = new List<ushort>();
        private List<List<ushort>> _ids = new List<List<ushort>>();
        private List<List<ushort>> _userIds = new List<List<ushort>>();
        private List<List<ushort>> _nextDfas = new List<List<ushort>>();
        private List<List<ushort>> _pushes = new List<List<ushort>>();
        private List<List<bool>> _pops = new List<List<bool>>();
        private int _flags;
        private List<string> _lexerStateNames = new List<string>();

        public const string InitialState = "INITIAL";
        public const string Dot = ".";
        public const string AllStates = "*";

        private static RegexFlags DefaultFlags =>
            OperatingSystem.IsWindows() ? RegexFlags.DotNotCrLf : RegexFlags.DotNotNewline;

        public Rules() : this(DefaultFlags)
        {
        }

        public Rules(RegexFlags flags)
        {
            _flags = (int)flags;
            PushState(InitialState);
        }

        public void Clear()
        {
            _statemap.Clear();
            _macroMap.Clear();
            _regexes.Clear();
            _regexStrings.Clear();
            _features.Clear();
            _ids.Clear();
            _userIds.Clear();
            _nextDfas.Clear();
            _pushes.Clear();
            _pops.Clear();
            _flags = (int)DefaultFlags;
            _lexerStateNames.Clear();
            PushState(InitialState);
        }

        public void Clear(ushort dfa)
        {
            if (_regexes.Count > dfa)
            {
                _regexes[dfa].Clear();
                _regexStrings[dfa].Clear();
                _features[dfa] = 0;
                _ids[dfa].Clear();
                _userIds[dfa].Clear();
                _nextDfas[dfa].Clear();
                _pushes[dfa].Clear();
                _pops[dfa].Clear();
            }
        }

        public RegexFlags Flags
        {
            get => (RegexFlags)_flags;
            set => _flags = (int)value;
        }

        /// <summary>The id of rules that should be skipped (~1).</summary>
        public static ushort Skip => unchecked((ushort)~1);

        /// <summary>The id returned at end of input (0).</summary>
        public static ushort Eoi => 0;

        /// <summary>The id reserved for unrecognised input (~0).</summary>
        public static ushort Npos => unchecked((ushort)~0);

        /// <summary>Name of the lexer start state with the given index.</summary>
        public string? State(ushort index)
        {
            if (index == 0)
                return InitialState;

            int i = index - 1;

            return _lexerStateNames.Count > i ? _lexerStateNames[i] : null;
        }

        /// <summary>Index of the named lexer start state (or <see cref="Npos"/>).</summary>
        public ushort State(string name)
        {
            return _statemap.TryGetValue(name, out ushort id) ? id : Npos;
        }

        public ushort PushState(string name)
        {
            Validate(name);

            if (!_statemap.ContainsKey(name))
            {
                _statemap.Add(name, (ushort)_statemap.Count);
                _regexes.Add(new List<List<ReToken>>());
                _regexStrings.Add(new List<string>());
                _features.Add(0);
                _ids.Add(new List<ushort>());
                _userIds.Add(new List<ushort>());
                _nextDfas.Add(new List<ushort>());
                _pushes.Add(new List<ushort>());
                _pops.Add(new List<bool>());

                if (name != InitialState)
                    _lexerStateNames.Add(name);
            }
            else
            {
                return _statemap[name];
            }

            if (_nextDfas.Count > Npos)
            {
                // Overflow
                throw new LexertlException("The id_type you have chosen cannot hold " +
                    "this many lexer start states.");
            }

            // Initial is not stored, so no need to - 1.
            return (ushort)_lexerStateNames.Count;
        }

        public void InsertMacro(string name, string regex)
        {
            Validate(name);

            if (!_macroMap.ContainsKey(name))
            {
                var tokensVec = Tokenise(regex, Npos, name);

                // There can only be one token_vector for a macro
                _macroMap[name] = tokensVec[tokensVec.Count - 1];
            }
            else
            {
                throw new LexertlException("Attempt to redefine MACRO '" + name + "'.");
            }
        }

        /// <summary>Adds a rule to INITIAL.</summary>
        public void Push(string regex, ushort id, ushort userId = 0xFFFF)
        {
            CheckForInvalidId(id);

            var tokensVec = Tokenise(regex, id, null);

            if (tokensVec[0][1].Type == TokenType.BOL)
                _features[0] |= (ushort)FeatureBit.Bol;

            List<ReToken> last = tokensVec[tokensVec.Count - 1];

            if (last[last.Count - 2].Type == TokenType.EOL)
                _features[0] |= (ushort)FeatureBit.Eol;

            if (id == Skip)
                _features[0] |= (ushort)FeatureBit.Skip;
            else if (id == Eoi)
                _features[0] |= (ushort)FeatureBit.Again;

            foreach (var tokens in tokensVec)
            {
                _regexStrings[0].Add(regex);
                _regexes[0].Add(tokens);
                _ids[0].Add(id);
                _userIds[0].Add(userId);
                _nextDfas[0].Add(0);
                _pushes[0].Add(Npos);
                _pops[0].Add(false);
            }
        }

        /// <summary>Adds a rule with no id (id is Eoi) that switches state.</summary>
        public void Push(string currDfa, string regex, string newDfa)
        {
            PushInternal(currDfa, regex, Eoi, newDfa, false, Npos);
        }

        /// <summary>Adds a rule with id that switches state.</summary>
        public void Push(string currDfa, string regex, ushort id, string newDfa,
            ushort userId = 0xFFFF)
        {
            PushInternal(currDfa, regex, id, newDfa, true, userId);
        }

        /// <summary>Reverses every regex (so that the lexer can match backwards).</summary>
        public void Reverse()
        {
            foreach (var state in _regexes)
                foreach (var regex in state)
                    ReverseTokens(regex);

            foreach (var pair in _macroMap)
                ReverseTokens(pair.Value);
        }

        internal SortedDictionary<string, ushort> Statemap => _statemap;
        internal Dictionary<string, List<ReToken>> Macros => _macroMap;
        internal List<List<List<ReToken>>> Regexes => _regexes;
        internal List<List<string>> RegexStrings => _regexStrings;
        internal List<ushort> Features => _features;
        internal List<List<ushort>> Ids => _ids;
        internal List<List<ushort>> UserIds => _userIds;
        internal List<List<ushort>> NextDfas => _nextDfas;
        internal List<List<ushort>> Pushes => _pushes;
        internal List<List<bool>> Pops => _pops;

        public bool Empty
        {
            get
            {
                foreach (var regex in _regexes)
                    if (regex.Count > 0)
                        return false;

                return true;
            }
        }

        // ------------------------------------------------------------------

        private List<List<ReToken>> Tokenise(string regex, ushort id, string? name)
        {
            var ret = new List<List<ReToken>>();
            var tokens = new List<ReToken>();
            var state = new ReTokeniserState(regex, 0, id, _flags, name);
            string macro = string.Empty;
            char diff = '\0';
            var abIndexes = new List<int>();

            tokens.Add(new ReToken());

            do
            {
                ReToken lhs = tokens[tokens.Count - 1];
                var rhs = new ReToken();

                ReTokeniser.Next(lhs, state, rhs);
                CheckDiffError(name, lhs, rhs, state);

                if (rhs.Type == TokenType.MACRO)
                {
                    ProcessMacro(name, ref rhs, ref macro, tokens, state, regex, diff);
                }
                else if (rhs.Type == TokenType.DIFF)
                {
                    ProcessDiff(name, rhs, state, ref macro, ref diff);
                    continue;
                }
                else if (diff == '\0')
                {
                    tokens.Add(rhs);
                    lhs = tokens[tokens.Count - 1];
                    macro = string.Empty;
                }

                // diff may have been set by previous conditional.
                if (diff != '\0')
                {
                    CheckDiff(name, lhs, rhs, state, diff);
                    diff = '\0';
                }
            } while (tokens[tokens.Count - 1].Type != TokenType.END);

            StripParens(tokens);

            if (name == null)
            {
                RecordAbstemious(tokens, abIndexes);
                Abstemious.Prune(tokens, abIndexes);
                // Need to fill ab_indexes again following prune
                RecordAbstemious(tokens, abIndexes);
            }

            CheckEmpty(name, tokens, state);

            if (abIndexes.Count == 0 && tokens[1].Type != TokenType.BOL)
                ret.Add(tokens);
            else
                ret = Split(tokens);

            return ret;
        }

        private void StripParens(List<ReToken> tokens)
        {
            for (;;)
            {
                int lhs = 1;
                int rhs = tokens.Count - 2;

                if (lhs < rhs &&
                    tokens[lhs].Type == TokenType.OPENPAREN &&
                    tokens[rhs].Type == TokenType.CLOSEPAREN &&
                    // regexes such as (a)(b) must not have their
                    // outer parenthesis removed.
                    BalancedParens(tokens, lhs + 1, rhs))
                {
                    tokens.RemoveRange(rhs, tokens.Count - 1 - rhs);
                    tokens.RemoveAt(lhs);
                }
                else
                {
                    break;
                }
            }
        }

        private static bool BalancedParens(List<ReToken> tokens, int iter, int end)
        {
            int parens = 0;

            for (; iter != end; ++iter)
            {
                switch (tokens[iter].Type)
                {
                    case TokenType.OPENPAREN:
                        ++parens;
                        break;
                    case TokenType.CLOSEPAREN:
                        if (parens == 0)
                            return false;

                        --parens;
                        break;
                }
            }

            return parens == 0;
        }

        private static void RecordAbstemious(List<ReToken> tokens, List<int> abIndexes)
        {
            int idx = 0;

            foreach (ReToken token in tokens)
            {
                switch (token.Type)
                {
                    case TokenType.AOPT:
                    case TokenType.AZEROORMORE:
                    case TokenType.AONEORMORE:
                    case TokenType.AREPEATN:
                        abIndexes.Add(idx);
                        break;
                }

                ++idx;
            }
        }

        private static string Where(string? name, ReTokeniserState state)
        {
            return name != null ? "macro " + name : "rule id " + state.Id;
        }

        private void CheckDiffError(string? name, ReToken lhs, ReToken rhs,
            ReTokeniserState state)
        {
            if (rhs.Type != TokenType.DIFF && lhs.Precedence(rhs.Type) == ' ')
            {
                var ss = new StringBuilder();

                ss.Append("A syntax error occurred: '").Append(lhs.PrecedenceString())
                    .Append("' against '").Append(rhs.PrecedenceString())
                    .Append("' preceding index ").Append(state.Index)
                    .Append(" in ").Append(Where(name, state)).Append('.');
                throw new LexertlException(ss.ToString());
            }
        }

        private void ProcessMacro(string? name, ref ReToken rhs, ref string macro,
            List<ReToken> tokens, ReTokeniserState state, string regex, char diff)
        {
            macro = rhs.Extra;

            if (!_macroMap.TryGetValue(rhs.Extra, out List<ReToken>? macroTokens))
            {
                throw new LexertlException("Unknown MACRO name '" + rhs.Extra + "'.");
            }

            bool multiple = macroTokens.Count > 3;
            ReToken first = macroTokens[1];
            ReToken second = macroTokens[macroTokens.Count - 2];
            bool bol = tokens.Count == 1 && first.Type == TokenType.BOL;
            bool caret = !bol && first.Type == TokenType.BOL;
            bool eol = state.Curr == regex.Length && second.Type == TokenType.EOL;
            bool dollar = !eol && second.Type == TokenType.EOL;

            if (diff != '\0')
            {
                if (multiple)
                {
                    var ss = new StringBuilder();

                    ss.Append("Single CHARSET must follow {-} or {+} at index ")
                        .Append(state.Index - 1).Append(" in ")
                        .Append(Where(name, state)).Append('.');
                    throw new LexertlException(ss.ToString());
                }

                rhs = macroTokens[1].Clone();
            }

            // Any macro with more than one charset (or quantifiers)
            // requires bracketing.
            if (multiple && !(bol || eol))
            {
                var open = new ReToken(TokenType.OPENPAREN);

                open.Str.Insert(new CharRange('(', '('));
                tokens.Add(open);
            }

            // Don't need to store token if it is diff.
            if (diff == '\0')
            {
                int startOffset = 1;
                int endOffset = 1;

                if (caret)
                {
                    var token = new ReToken(TokenType.CHARSET);

                    token.Str.Insert(new CharRange('^', '^'));
                    tokens.Add(token);
                    ++startOffset;
                }

                if (dollar)
                    ++endOffset;

                // Don't insert BEGIN or END tokens
                for (int i = startOffset; i < macroTokens.Count - endOffset; ++i)
                    tokens.Add(macroTokens[i].Clone());

                if (dollar)
                {
                    var token = new ReToken(TokenType.CHARSET);

                    token.Str.Insert(new CharRange('$', '$'));
                    tokens.Add(token);
                }
            }

            if (multiple && !(bol || eol))
            {
                var close = new ReToken(TokenType.CLOSEPAREN);

                close.Str.Insert(new CharRange(')', ')'));
                tokens.Add(close);
            }
        }

        private void ProcessDiff(string? name, ReToken rhs, ReTokeniserState state,
            ref string macro, ref char diff)
        {
            if (macro.Length != 0)
            {
                var macroTokens = _macroMap[macro];

                if (macroTokens.Count > 3)
                {
                    var ss = new StringBuilder();

                    ss.Append("Single CHARSET must precede {-} or {+} at index ")
                        .Append(state.Index - 1).Append(" in ")
                        .Append(Where(name, state)).Append('.');
                    throw new LexertlException(ss.ToString());
                }
            }

            diff = rhs.Extra[0];
            macro = string.Empty;
        }

        private void CheckDiff(string? name, ReToken lhs, ReToken rhs,
            ReTokeniserState state, char diff)
        {
            if (rhs.Type != TokenType.CHARSET)
            {
                var ss = new StringBuilder();

                ss.Append("CHARSET must follow {-} or {+} at index ")
                    .Append(state.Index - 1).Append(" in ")
                    .Append(Where(name, state)).Append('.');
                throw new LexertlException(ss.ToString());
            }

            switch (diff)
            {
                case '-':
                    lhs.Str.Remove(rhs.Str);

                    if (lhs.Str.Empty)
                    {
                        var ss = new StringBuilder();

                        ss.Append("Empty charset created by {-} at index ")
                            .Append(state.Index - 1).Append(" in ")
                            .Append(Where(name, state)).Append('.');
                        throw new LexertlException(ss.ToString());
                    }

                    break;
                case '+':
                    lhs.Str.Insert(rhs.Str);
                    break;
            }
        }

        private void CheckEmpty(string? name, List<ReToken> tokens, ReTokeniserState state)
        {
            if (tokens.Count == 2 && (_flags & (int)RegexFlags.MatchZeroLen) == 0)
            {
                throw new LexertlException("Empty regex in " + Where(name, state) +
                    " is not allowed.");
            }
        }

        private List<List<ReToken>> Split(List<ReToken> tokens)
        {
            var ret = new List<List<ReToken>>();
            int parens = 0;
            int start = 1;
            int end = 0;

            foreach (ReToken token in tokens)
            {
                switch (token.Type)
                {
                    case TokenType.OPENPAREN:
                        ++parens;
                        break;
                    case TokenType.CLOSEPAREN:
                        --parens;
                        break;
                    case TokenType.OR:
                        if (parens == 0)
                        {
                            var newTokens = new List<ReToken> { new ReToken() };

                            newTokens.AddRange(tokens.GetRange(start, end - start));
                            newTokens.Add(new ReToken(TokenType.END));
                            ret.Add(newTokens);
                            start = end + 1;
                        }

                        break;
                    case TokenType.END:
                    {
                        var newTokens = new List<ReToken> { new ReToken() };

                        newTokens.AddRange(tokens.GetRange(start, end - start));
                        newTokens.Add(new ReToken(TokenType.END));
                        ret.Add(newTokens);
                        break;
                    }
                }

                ++end;
            }

            return ret;
        }

        private static void ReverseTokens(List<ReToken> vector)
        {
            int n = vector.Count;
            var newVector = new List<ReToken>(n);

            for (int i = 0; i < n; ++i)
                newVector.Add(new ReToken());

            // reverse iterator position (index into the original vector)
            int iter = n - 1;
            int dest = 0;
            // -1 represents rend()
            var stack = new Stack<int>();

            for (; iter >= 0; --iter, ++dest)
            {
                ReToken cur = vector[iter];

                switch (cur.Type)
                {
                    case TokenType.BEGIN:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.END;
                        break;
                    case TokenType.BOL:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.EOL;
                        break;
                    case TokenType.EOL:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.BOL;
                        break;
                    case TokenType.OPENPAREN:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.CLOSEPAREN;

                        if (stack.Peek() != -1)
                        {
                            ++dest;
                            newVector[dest].Swap(vector[stack.Peek()]);
                        }

                        stack.Pop();
                        break;
                    case TokenType.CLOSEPAREN:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.OPENPAREN;
                        stack.Push(-1);
                        break;
                    case TokenType.OPT:
                    case TokenType.AOPT:
                    case TokenType.ZEROORMORE:
                    case TokenType.AZEROORMORE:
                    case TokenType.ONEORMORE:
                    case TokenType.AONEORMORE:
                    case TokenType.REPEATN:
                    case TokenType.AREPEATN:
                    {
                        int temp = iter - 1;

                        if (vector[temp].Type == TokenType.CLOSEPAREN)
                        {
                            stack.Push(iter);
                            --iter;
                            vector[iter].Swap(newVector[dest]);
                            newVector[dest].Type = TokenType.OPENPAREN;
                        }
                        else
                        {
                            newVector[dest].Swap(vector[temp]);
                            ++dest;
                            newVector[dest].Swap(vector[iter]);
                            --iter;
                        }

                        break;
                    }
                    case TokenType.END:
                        cur.Swap(newVector[dest]);
                        newVector[dest].Type = TokenType.BEGIN;
                        break;
                    default:
                        // OR
                        // CHARSET
                        cur.Swap(newVector[dest]);
                        break;
                }
            }

            vector.Clear();
            vector.AddRange(newVector);
        }

        private void PushInternal(string currDfa, string regex, ushort id,
            string newDfa, bool check, ushort userId)
        {
            bool star = currDfa == "*";
            bool dot = newDfa == ".";
            bool push = newDfa.Length > 0 && newDfa[0] == '>';
            string? pushDfa = null;
            bool pop = newDfa.Length > 0 && newDfa[0] == '<';

            if (push || pop)
                newDfa = newDfa.Substring(1);

            if (check)
                CheckForInvalidId(id);

            if (!dot && !pop)
            {
                int colon = newDfa.IndexOf(':');

                if (colon >= 0)
                    pushDfa = newDfa.Substring(colon + 1);

                Validate(colon >= 0 ? newDfa.Substring(0, colon) : newDfa);

                if (!push && pushDfa != null)
                {
                    throw new LexertlException("Exit state is missing '>' for rule id " +
                        id + ".");
                }

                if (pushDfa != null)
                    Validate(pushDfa);
            }

            // npos means pop here
            ushort newDfaId = Npos;
            ushort pushDfaId = Npos;
            var nextDfas = new List<ushort>();

            if (!dot && !pop)
            {
                string target = pushDfa != null ?
                    newDfa.Substring(0, newDfa.IndexOf(':')) : newDfa;

                if (!_statemap.TryGetValue(target, out newDfaId))
                    throw new LexertlException("Unknown state name '" + target + "'.");

                if (pushDfa != null && !_statemap.TryGetValue(pushDfa, out pushDfaId))
                    throw new LexertlException("Unknown state name '" + pushDfa + "'.");
            }

            if (star)
            {
                int size = _statemap.Count;

                for (ushort i = 0; i < size; ++i)
                    nextDfas.Add(i);
            }
            else
            {
                foreach (string part in currDfa.Split(','))
                {
                    Validate(part);

                    if (!_statemap.TryGetValue(part, out ushort idx))
                        throw new LexertlException("Unknown state name '" + part + "'.");

                    nextDfas.Add(idx);
                }
            }

            foreach (ushort curr in nextDfas)
            {
                var tokensVec = Tokenise(regex, id, null);

                if (tokensVec[0][1].Type == TokenType.BOL)
                    _features[curr] |= (ushort)FeatureBit.Bol;

                List<ReToken> last = tokensVec[tokensVec.Count - 1];

                if (last[last.Count - 2].Type == TokenType.EOL)
                    _features[curr] |= (ushort)FeatureBit.Eol;

                if (id == Skip)
                    _features[curr] |= (ushort)FeatureBit.Skip;
                else if (id == Eoi)
                    _features[curr] |= (ushort)FeatureBit.Again;

                if (push || pop)
                    _features[curr] |= (ushort)FeatureBit.Recursive;

                foreach (var tokens in tokensVec)
                {
                    _regexStrings[curr].Add(regex);
                    _regexes[curr].Add(tokens);
                    _ids[curr].Add(id);
                    _userIds[curr].Add(userId);
                    _nextDfas[curr].Add(dot ? curr : newDfaId);

                    ushort pushId = Npos;

                    if (push)
                        pushId = pushDfa != null ? pushDfaId : curr;

                    _pushes[curr].Add(pushId);
                    _pops[curr].Add(pop);
                }
            }
        }

        private static void Validate(string name)
        {
            if (string.IsNullOrEmpty(name) ||
                (name[0] != '_' && !(name[0] >= 'A' && name[0] <= 'Z') &&
                !(name[0] >= 'a' && name[0] <= 'z')))
            {
                throw new LexertlException("Invalid name '" + name + "'.");
            }

            for (int i = 1; i < name.Length; ++i)
            {
                char c = name[i];

                if (c != '_' && c != '-' && !(c >= 'A' && c <= 'Z') &&
                    !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9'))
                {
                    throw new LexertlException("Invalid name '" + name + "'.");
                }
            }
        }

        private static void CheckForInvalidId(ushort id)
        {
            if (id == Eoi)
                throw new LexertlException("Cannot re-use the id for eoi.");

            if (id == Npos)
                throw new LexertlException("The id npos is reserved for the UNKNOWN token.");
        }
    }
}
