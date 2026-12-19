// Port of lexertl17 internals.hpp and state_machine.hpp
using System;
using System.Collections.Generic;

namespace Lexertl
{
    /// <summary>The raw tables of a state machine.</summary>
    public sealed class Internals
    {
        public ushort Eoi;
        // One 256 entry lookup table (byte -> alphabet index) per DFA
        public List<ushort[]> Lookup = new List<ushort[]>();
        public List<ushort> DfaAlphabet = new List<ushort>();
        public ushort Features;
        public List<ushort[]> Dfa = new List<ushort[]>();

        public void Clear()
        {
            Eoi = 0;
            Lookup.Clear();
            DfaAlphabet.Clear();
            Features = 0;
            Dfa.Clear();
        }

        public bool Empty => Dfa.Count == 0;

        internal void AddStates(int num)
        {
            for (int i = 0; i < num; ++i)
            {
                // lookup *always* has a size 256 now.
                var lookup = new ushort[256];

                Array.Fill(lookup, (ushort)StateIndex.DeadState);
                Lookup.Add(lookup);
                DfaAlphabet.Add(0);
                Dfa.Add(Array.Empty<ushort>());
            }
        }

        public void Swap(Internals rhs)
        {
            (Eoi, rhs.Eoi) = (rhs.Eoi, Eoi);
            (Lookup, rhs.Lookup) = (rhs.Lookup, Lookup);
            (DfaAlphabet, rhs.DfaAlphabet) = (rhs.DfaAlphabet, DfaAlphabet);
            (Features, rhs.Features) = (rhs.Features, Features);
            (Dfa, rhs.Dfa) = (rhs.Dfa, Dfa);
        }
    }

    /// <summary>
    /// A compiled lexer: a DFA per lexer start state. Build one with
    /// <see cref="Generator.Build"/> and run it with <see cref="Lookup"/>.
    /// Input is UTF-16 text and each char is matched as two bytes.
    /// </summary>
    public sealed class StateMachine
    {
        private readonly Internals _internals = new Internals();

        public static ushort Npos => unchecked((ushort)~0);
        public static ushort Skip => unchecked((ushort)~1);

        public void Clear() => _internals.Clear();
        public Internals Data => _internals;
        public bool Empty => _internals.Empty;
        public ushort Eoi => _internals.Eoi;

        public void Swap(StateMachine rhs) => _internals.Swap(rhs._internals);

        /// <summary>Merges equivalent DFA states.</summary>
        public void Minimise()
        {
            int dfas = _internals.Dfa.Count;

            for (int i = 0; i < dfas; ++i)
            {
                int dfaAlphabet = _internals.DfaAlphabet[i];
                ushort[] dfa = _internals.Dfa[i];

                if (dfaAlphabet != 0)
                {
                    int size;

                    do
                    {
                        size = dfa.Length;
                        dfa = MinimiseDfa(dfaAlphabet, dfa, size);
                    } while (dfa.Length != size);

                    _internals.Dfa[i] = dfa;
                }
            }
        }

        private static ushort[] MinimiseDfa(int dfaAlphabet, ushort[] dfa, int size)
        {
            var lookup = new ushort[size / dfaAlphabet];

            if (lookup.Length == 0)
                return dfa;

            Array.Fill(lookup, Npos);

            int first = 0;
            int end = size;
            ushort index = 1;
            ushort newIndex = 1;
            var indexSet = new SortedSet<ushort>();
            ushort bolIndex = dfa[0];

            lookup[0] = 0;
            // Only one 'jam' state, so skip it.
            first += dfaAlphabet;

            for (; first < end; first += dfaAlphabet, ++index)
            {
                int second = first + dfaAlphabet;

                for (int currIndex = index + 1; second < end;
                    ++currIndex, second += dfaAlphabet)
                {
                    if (indexSet.Contains((ushort)currIndex))
                        continue;

                    if (new ReadOnlySpan<ushort>(dfa, first, dfaAlphabet).
                        SequenceEqual(new ReadOnlySpan<ushort>(dfa, second, dfaAlphabet)))
                    {
                        indexSet.Add((ushort)currIndex);
                        lookup[currIndex] = newIndex;
                    }
                }

                if (lookup[index] == Npos)
                {
                    lookup[index] = newIndex;
                    ++newIndex;
                }
            }

            if (indexSet.Count == 0)
                return dfa;

            var newDfa = new ushort[size - indexSet.Count * dfaAlphabet];

            Array.Copy(dfa, 0, newDfa, 0, dfaAlphabet);

            int ptr = dfaAlphabet;
            int newPtr = dfaAlphabet;
            int states = size / dfaAlphabet;

            if (bolIndex != 0)
                newDfa[0] = lookup[bolIndex];

            for (index = 1; index < states; ++index)
            {
                if (indexSet.Contains(index))
                {
                    ptr += dfaAlphabet;
                    continue;
                }

                newDfa[newPtr + StateIndex.EndState] = dfa[ptr + StateIndex.EndState];
                newDfa[newPtr + StateIndex.Id] = dfa[ptr + StateIndex.Id];
                newDfa[newPtr + StateIndex.UserId] = dfa[ptr + StateIndex.UserId];
                newDfa[newPtr + StateIndex.PushDfa] = dfa[ptr + StateIndex.PushDfa];
                newDfa[newPtr + StateIndex.NextDfa] = dfa[ptr + StateIndex.NextDfa];
                newDfa[newPtr + StateIndex.Eol] = lookup[dfa[ptr + StateIndex.Eol]];
                newPtr += StateIndex.Transitions;
                ptr += StateIndex.Transitions;

                for (int i = StateIndex.Transitions; i < dfaAlphabet; ++i)
                    newDfa[newPtr++] = lookup[dfa[ptr++]];
            }

            return newDfa;
        }
    }
}
