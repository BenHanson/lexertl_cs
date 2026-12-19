// Port of lexertl17 match_results.hpp, lookup.hpp, iterator.hpp
using System;
using System.Collections.Generic;

namespace Lexertl
{
    /// <summary>
    /// The result of a <see cref="Lex.Lookup(StateMachine, MatchResults)"/>.
    /// Positions are indexes into <see cref="Input"/>.
    /// </summary>
    public class MatchResults
    {
        public string Input = string.Empty;
        public ushort Id;
        public ushort UserId = unchecked((ushort)~0);
        /// <summary>Start of the match.</summary>
        public int First;
        /// <summary>End of the match (one past the last char).</summary>
        public int Second;
        /// <summary>End of the input.</summary>
        public int Eoi;
        public bool Bol = true;
        public ushort State;

        public MatchResults()
        {
        }

        public MatchResults(string input, bool bol = true, ushort state = 0) :
            this(input, 0, input.Length, bol, state)
        {
        }

        public MatchResults(string input, int start, int end, bool bol = true,
            ushort state = 0)
        {
            Input = input;
            First = start;
            Second = start;
            Eoi = end;
            Bol = bol;
            State = state;
        }

        public static ushort Npos => unchecked((ushort)~0);
        public static ushort Skip => unchecked((ushort)~1);

        public int Length => Second - First;

        public string Str() => Input.Substring(First, Second - First);

        public string Substr(int soffset, int eoffset)
        {
            // Offsets that do not fit give an empty string
            if (soffset > Length || eoffset > Length - soffset)
                return string.Empty;

            return Input.Substring(First + soffset, Length - soffset - eoffset);
        }

        public ReadOnlySpan<char> View() =>
            First == Eoi ? ReadOnlySpan<char>.Empty :
            Input.AsSpan(First, Length);

        public ReadOnlySpan<char> Subview(int soffset, int eoffset)
        {
            if (First == Eoi || soffset > Length || eoffset > Length - soffset)
                return ReadOnlySpan<char>.Empty;

            return Input.AsSpan(First + soffset, Length - soffset - eoffset);
        }

        public virtual void Clear()
        {
            Id = 0;
            UserId = Npos;
            First = Eoi;
            Second = Eoi;
            Bol = true;
            State = 0;
        }

        public virtual void Reset(string input)
        {
            Reset(input, 0, input.Length);
        }

        public virtual void Reset(string input, int start, int end)
        {
            Input = input;
            Id = 0;
            UserId = Npos;
            First = start;
            Second = start;
            Eoi = end;
            Bol = true;
            State = 0;
        }

        public virtual MatchResults Clone() => (MatchResults)MemberwiseClone();

        public override string ToString() => Str();

        public override bool Equals(object? obj) =>
            obj is MatchResults rhs && Id == rhs.Id && UserId == rhs.UserId &&
            First == rhs.First && Second == rhs.Second && Eoi == rhs.Eoi &&
            Bol == rhs.Bol && State == rhs.State;

        public override int GetHashCode() => HashCode.Combine(Id, First, Second, Eoi, State);
    }

    /// <summary>
    /// Match results for state machines with push/pop rules
    /// (the C++ recursive_match_results).
    /// </summary>
    public sealed class RecursiveMatchResults : MatchResults
    {
        internal Stack<(ushort first, ushort second)> Stack =
            new Stack<(ushort first, ushort second)>();

        public RecursiveMatchResults()
        {
        }

        public RecursiveMatchResults(string input, bool bol = true, ushort state = 0) :
            base(input, bol, state)
        {
        }

        public RecursiveMatchResults(string input, int start, int end,
            bool bol = true, ushort state = 0) : base(input, start, end, bol, state)
        {
        }

        public override void Clear()
        {
            base.Clear();
            Stack.Clear();
        }

        public override void Reset(string input, int start, int end)
        {
            base.Reset(input, start, end);
            Stack.Clear();
        }

        public override MatchResults Clone()
        {
            var copy = (RecursiveMatchResults)MemberwiseClone();

            copy.Stack = new Stack<(ushort first, ushort second)>(
                new Stack<(ushort first, ushort second)>(Stack));
            return copy;
        }
    }

    public static class Lex
    {
        /// <summary>
        /// Finds the next token (the longest match) and stores it in results.
        /// results.Id is the state machine's Eoi (0) at the end of the input
        /// and <see cref="MatchResults.Npos"/> for unrecognised input.
        /// </summary>
        public static void Lookup(StateMachine sm, MatchResults results)
        {
            Next(sm, results);
        }

        /// <summary>Enumerates all of the tokens in input (like lexertl::iterator).</summary>
        public static IEnumerable<MatchResults> Tokens(StateMachine sm, string input,
            bool bol = true, ushort state = 0)
        {
            MatchResults results = (sm.Data.Features & (int)FeatureBit.Recursive) != 0 ?
                new RecursiveMatchResults(input, bol, state) :
                new MatchResults(input, bol, state);

            for (;;)
            {
                Next(sm, results);

                if (results.First == results.Eoi)
                    yield break;

                yield return results.Clone();
            }
        }

        private struct LookupState
        {
            public ushort[] LookupTable;
            public int DfaAlphabet;
            public ushort[] Dfa;
            public int Ptr;
            public bool EndState;
            public ushort Id;
            public ushort Uid;
            public bool Bol;
            public bool EndBol;
            public ushort EolState;
            public ushort StartState;
            public bool Pop;
            public ushort PushDfa;

            public LookupState(Internals internals, bool bol, ushort state)
            {
                LookupTable = internals.Lookup[state];
                DfaAlphabet = internals.DfaAlphabet[state];
                Dfa = internals.Dfa[state];
                Ptr = DfaAlphabet;
                EndState = Dfa[Ptr] != 0;
                Id = Dfa[Ptr + StateIndex.Id];
                Uid = Dfa[Ptr + StateIndex.UserId];
                Bol = bol;
                EndBol = bol;
                EolState = 0;
                StartState = state;
                Pop = (Dfa[Ptr] & StateBit.PopDfa) != 0;
                PushDfa = Dfa[Ptr + StateIndex.PushDfa];
            }

            public void ResetRecursive()
            {
                Pop = (Dfa[Ptr] & StateBit.PopDfa) != 0;
                PushDfa = Dfa[Ptr + StateIndex.PushDfa];
            }

            public void BolStartState()
            {
                if (Bol)
                {
                    ushort state = Dfa[0];

                    if (state != 0)
                        Ptr = state * DfaAlphabet;
                }
            }

            public bool IsEol(int curr)
            {
                EolState = Dfa[Ptr + StateIndex.Eol];

                bool ret = EolState != 0 && (curr == '\r' || curr == '\n');

                if (ret)
                    Ptr = EolState * DfaAlphabet;

                return ret;
            }

            // Each 16 bit char is matched as two bytes (msb first)
            public ushort NextChar(char prevChar)
            {
                ushort state = 0;

                for (int i = 0; i < 2; ++i)
                {
                    int b = i == 0 ? (prevChar >> 8) & 0xff : prevChar & 0xff;

                    state = Dfa[Ptr + LookupTable[b]];

                    if (state == 0)
                        break;

                    Ptr = state * DfaAlphabet;
                }

                return state;
            }

            public void SetBol(char prevChar)
            {
                Bol = prevChar == '\n';
            }

            public void SetEndState(ref int endToken, int curr)
            {
                if (Dfa[Ptr] != 0)
                {
                    EndState = true;
                    EndBol = Bol;
                    Id = Dfa[Ptr + StateIndex.Id];
                    Uid = Dfa[Ptr + StateIndex.UserId];
                    ResetRecursive();
                    StartState = Dfa[Ptr + StateIndex.NextDfa];
                    endToken = curr;
                }
            }

            public void CheckEol(ref int endToken, ref int curr, ushort npos, int eoi)
            {
                if (EolState != npos && curr == eoi)
                {
                    EolState = Dfa[Ptr + StateIndex.Eol];

                    if (EolState != 0)
                    {
                        Ptr = EolState * DfaAlphabet;
                        SetEndState(ref endToken, curr);
                    }
                }
            }
        }

        private static void Next(StateMachine sm, MatchResults results)
        {
            Internals internals = sm.Data;
            string input = results.Input;
            var recursive = results as RecursiveMatchResults;
            int endToken = results.Second;
            int curr;

        skip:
            curr = results.Second;
            results.First = curr;

        again:
            if (curr == results.Eoi)
            {
                results.Id = internals.Eoi;
                results.UserId = MatchResults.Npos;
                return;
            }

            var lu = new LookupState(internals, results.Bol, results.State);

            lu.BolStartState();

            while (curr != results.Eoi)
            {
                if (!lu.IsEol(input[curr]))
                {
                    char prevChar = input[curr];
                    ushort state = lu.NextChar(prevChar);

                    lu.SetBol(prevChar);

                    if (state == 0)
                    {
                        lu.IsEol(MatchResults.Npos);
                        break;
                    }

                    ++curr;
                }

                lu.SetEndState(ref endToken, curr);
            }

            lu.CheckEol(ref endToken, ref curr, MatchResults.Npos, results.Eoi);

            if (lu.EndState)
            {
                // Return longest match
                if (recursive != null)
                {
                    if (lu.Pop)
                    {
                        if (recursive.Stack.Count == 0)
                            throw new LexertlException("Stack underflow in lookup_state::pop().");

                        lu.StartState = recursive.Stack.Pop().first;
                    }
                    else if (lu.PushDfa != MatchResults.Npos)
                    {
                        recursive.Stack.Push((lu.PushDfa, lu.Id));
                    }
                }

                results.State = lu.StartState;
                results.Bol = lu.EndBol;
                results.Second = endToken;

                if (lu.Id == StateMachine.Skip) goto skip;

                bool idEoi = lu.Id == internals.Eoi;

                if (!idEoi && recursive != null)
                {
                    idEoi = lu.Pop && recursive.Stack.Count > 0 &&
                        recursive.Stack.Peek().second == internals.Eoi;
                }
                else if (idEoi && recursive != null)
                {
                    idEoi = true;
                }

                if (idEoi)
                {
                    curr = endToken;
                    goto again;
                }
            }
            else
            {
                results.Second = endToken;
                results.Bol = results.Second < results.Eoi && input[results.Second] == '\n';
                results.First = results.Second;
                // No match causes char to be skipped
                ++results.Second;
                lu.Id = MatchResults.Npos;
                lu.Uid = MatchResults.Npos;
            }

            results.Id = lu.Id;
            results.UserId = lu.Uid;
        }
    }
}
