// Port of lexertl17 generator.hpp (the state_machine / DFA / compressed path).
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Lexertl
{
    /// <summary>Builds a <see cref="StateMachine"/> from <see cref="Rules"/>.</summary>
    public static class Generator
    {
        private const ushort Npos = 0xFFFF;

        /// <summary>Compiles the rules into the state machine.</summary>
        public static void Build(Rules rules, StateMachine sm)
        {
            int size = rules.Statemap.Count;
            // Strong exception guarantee
            var internals = new Internals();
            var tempSm = new StateMachine();
            var nodePtrVector = new List<Node>();
            var usedIds = new HashSet<ushort>();
            ushort uniqueId = 0;

            internals.Eoi = Rules.Eoi;
            internals.AddStates(size);

            for (int index = 0; index < size; ++index)
            {
                if (rules.Regexes[index].Count == 0)
                {
                    throw new LexertlException("Lexer states with no rules are not allowed " +
                        "(lexer state " + index + ".)");
                }

                // Note that the following variables are per DFA.
                // Map of regex charset tokens (strings) to index
                var charsetMap = new SortedDictionary<StringToken, ushort>();
                // Used to fix up $ and \n clashes.
                ushort crId = Npos;
                ushort nlId = Npos;
                // Regex syntax tree
                Node root = BuildTree(rules, index, nodePtrVector, charsetMap,
                    ref crId, ref nlId, ref uniqueId);

                CheckZeroLen(rules, charsetMap, root);
                BuildDfa(charsetMap, root, internals, index, ref crId, ref nlId,
                    (int)rules.Flags, usedIds);

                if (internals.Dfa[index].Length / internals.DfaAlphabet[index] >= Npos)
                {
                    // Overflow
                    throw new LexertlException("The id_type you have chosen " +
                        "cannot hold this many DFA rows.");
                }
            }

            CheckSuppressed(rules, uniqueId, usedIds);
            Create(internals, tempSm, rules.Features);
            sm.Swap(tempSm);
        }

        private static Node BuildTree(Rules rules, int dfa, List<Node> nodePtrVector,
            SortedDictionary<StringToken, ushort> charsetMap, ref ushort crId,
            ref ushort nlId, ref ushort uniqueId)
        {
            var parser = new Parser(nodePtrVector, charsetMap);
            var regexes = rules.Regexes[dfa];
            var ids = rules.Ids[dfa];
            var userIds = rules.UserIds[dfa];
            var nextDfas = rules.NextDfas[dfa];
            var pushes = rules.Pushes[dfa];
            var pops = rules.Pops[dfa];
            bool seenBol = (rules.Features[dfa] & (int)FeatureBit.Bol) != 0;

            Node root = parser.Parse(regexes[0], ids[0], userIds[0], ++uniqueId,
                nextDfas[0], pushes[0], pops[0], ref crId, ref nlId, seenBol);

            // Build syntax trees
            for (int i = 1; i < regexes.Count; ++i)
            {
                Node rhs = parser.Parse(regexes[i], ids[i], userIds[i], ++uniqueId,
                    nextDfas[i], pushes[i], pops[i], ref crId, ref nlId, seenBol);

                nodePtrVector.Add(new SelectionNode(root, rhs));
                root = nodePtrVector[nodePtrVector.Count - 1];
            }

            return root;
        }

        private static void BuildDfa(SortedDictionary<StringToken, ushort> charsetMap,
            Node root, Internals internals, int dfaIndex, ref ushort crId,
            ref ushort nlId, int flags, HashSet<ushort> usedIds)
        {
            // partitioned charset list
            var charsetList = new List<Charset>();
            // vector mapping token indexes to partitioned token index sets
            var setMapping = new List<SortedSet<ushort>>();
            var dfa = new List<ushort>();
            List<Node> followpos = root.Firstpos;
            var seenSets = new List<HashSet<Node>>();
            var seenVectors = new List<List<Node>>();
            var hashVector = new List<long>();
            ushort zeroId = Npos;
            var eolSet = new SortedSet<ushort>();
            // Rule order of the rule that ends each state (0 is the jam state)
            var uniqueIds = new List<ushort> { 0 };

            for (int i = 0; i < charsetMap.Count; ++i)
                setMapping.Add(new SortedSet<ushort>());

            PartitionCharsets(charsetMap, charsetList);
            BuildSetMapping(charsetList, internals, dfaIndex, setMapping);

            if (crId != Npos || nlId != Npos)
            {
                if (crId != Npos)
                    crId = setMapping[crId].Min;

                if (nlId != Npos)
                    nlId = setMapping[nlId].Min;

                // compressed
                if (charsetMap.TryGetValue(new StringToken(0, 0, StringToken.ByteMax),
                    out ushort zeroIdx))
                    zeroId = setMapping[zeroIdx].Min;
                else
                    zeroId = 0;
            }

            int dfaAlphabet = charsetList.Count + StateIndex.Transitions +
                (crId == Npos && nlId == Npos ? 0 : 1);

            if (dfaAlphabet > Npos)
            {
                // Overflow
                throw new LexertlException("The id_type you have chosen cannot hold " +
                    "the dfa alphabet.");
            }

            internals.DfaAlphabet[dfaIndex] = (ushort)dfaAlphabet;
            // 'jam' state
            Resize(dfa, dfaAlphabet);
            Closure(followpos, seenSets, seenVectors, hashVector, dfaAlphabet, dfa,
                uniqueIds, flags, usedIds);

            // Loop over states
            for (int index = 0; index < seenVectors.Count; ++index)
            {
                var equivList = new List<Equivset>();

                // Intersect charsets
                BuildEquivList(seenVectors[index], setMapping, equivList);

                foreach (Equivset equivset in equivList)
                {
                    ushort transition = Closure(equivset.Followpos, seenSets,
                        seenVectors, hashVector, dfaAlphabet, dfa, uniqueIds,
                        flags, usedIds);

                    if (transition != Npos)
                    {
                        // The end state is set as part of closure(),
                        // so wait until here to check for it.
                        int ptr = (index + 1) * dfaAlphabet;

                        // Prune abstemious transitions from end states.
                        if (!(dfa[ptr] != 0 && (dfa[ptr] & StateBit.Greedy) == 0 &&
                            equivset.Greedy == GreedyRepeat.No))
                        {
                            SetTransitions(transition, equivset, dfa, ptr, index, eolSet);
                        }
                    }
                }
            }

            FixEolTies(eolSet, uniqueIds, dfa, dfaAlphabet);
            FixClashes(eolSet, crId, nlId, zeroId, dfa, dfaAlphabet);
            internals.Dfa[dfaIndex] = dfa.ToArray();
        }

        private static void Resize(List<ushort> list, int newSize)
        {
            int diff = newSize - list.Count;

            if (diff > 0)
                list.AddRange(new ushort[diff]);
            else if (diff < 0)
                list.RemoveRange(newSize, -diff);
        }

        private static void SetTransitions(ushort transition, Equivset equivset,
            List<ushort> dfa, int ptr, int index, SortedSet<ushort> eolSet)
        {
            foreach (ushort i in equivset.IndexVector)
            {
                if (i == Parser.BolToken)
                {
                    dfa[0] = transition;
                }
                else if (i == Parser.EolToken)
                {
                    dfa[ptr + StateIndex.Eol] = transition;
                    eolSet.Add((ushort)(index + 1));
                }
                else
                {
                    dfa[ptr + i + StateIndex.Transitions] = transition;
                }
            }
        }

        private const string MatchZeroLenHint =
            "\n(Use regex_flags::match_zero_len to suppress this error.)";

        private static void CheckZeroLen(Rules rules,
            SortedDictionary<StringToken, ushort> charsetMap, Node root)
        {
            if ((rules.Flags & RegexFlags.MatchZeroLen) == 0)
            {
                if (charsetMap.Count == 0)
                {
                    throw new LexertlException("No chars are consumed by the regex(es)." +
                        MatchZeroLenHint);
                }

                foreach (Node node in root.Firstpos)
                {
                    if (node.EndState)
                    {
                        throw new LexertlException("The following regex can match zero chars: " +
                            RegexFromIdx(node.UniqueId - 1, rules.RegexStrings) +
                            MatchZeroLenHint);
                    }

                    ushort token = node.Token;

                    if (token == Parser.BolToken)
                    {
                        foreach (Node follow in node.Followpos)
                        {
                            if (follow.EndState)
                            {
                                throw new LexertlException("regex '^' matches zero chars." +
                                    MatchZeroLenHint);
                            }
                            else if (follow.Token == Parser.EolToken)
                            {
                                throw new LexertlException("regex '^$' matches zero chars." +
                                    MatchZeroLenHint);
                            }
                        }
                    }
                    else if (token == Parser.EolToken)
                    {
                        throw new LexertlException("regex '$' matches zero chars." +
                            MatchZeroLenHint);
                    }
                }
            }
        }

        private static void CheckSuppressed(Rules rules, ushort uniqueId,
            HashSet<ushort> usedIds)
        {
            if ((rules.Flags & RegexFlags.AllowSuppressedRules) == 0)
            {
                for (int id = 0; id < uniqueId; ++id)
                {
                    if (!usedIds.Contains((ushort)(id + 1)))
                    {
                        throw new LexertlException("The following regex cannot be matched: " +
                            RegexFromIdx(id, rules.RegexStrings) +
                            "\n(Use regex_flags::allow_suppressed_rules " +
                            "to suppress this error.)");
                    }
                }
            }
        }

        private static string RegexFromIdx(int idx, List<List<string>> regexes)
        {
            foreach (var regexVec in regexes)
            {
                if (idx >= regexVec.Count)
                    idx -= regexVec.Count;
                else
                    return regexVec[idx];
            }

            return string.Empty;
        }

        // Gives the state that follows '$' its own copy.
        // That state is shared by every path that ends in an identical '$'
        // (e.g. "a$" and "b$" in "(a|b)$"), so patching it in place would
        // leak the \r / \n transitions to unrelated paths.
        private static ushort CloneState(List<ushort> dfa, ushort state, int dfaAlphabet)
        {
            int newState = dfa.Count / dfaAlphabet;

            if (newState >= Npos)
            {
                throw new LexertlException("The id_type you have chosen cannot " +
                    "hold all the dfa states.");
            }

            dfa.AddRange(new ushort[dfaAlphabet]);

            for (int i = 0; i < dfaAlphabet; ++i)
                dfa[newState * dfaAlphabet + i] = dfa[state * dfaAlphabet + i];

            return (ushort)newState;
        }

        // A state that is an end state, and whose $ also leads to an end
        // state, matches at the same position either way ($ consumes
        // nothing). Lookup lets the $ path override the state's own end
        // state, which is wrong when the state's own rule comes first.
        // In that case give the state its own copy of the $ state that
        // ends with the state's own rule.
        private static void FixEolTies(SortedSet<ushort> eolSet,
            List<ushort> uniqueIds, List<ushort> dfa, int dfaAlphabet)
        {
            const int end = StateIndex.EndState;
            const int eol = StateIndex.Eol;
            const int to = StateIndex.NextDfa;

            foreach (ushort state in eolSet)
            {
                int row = state * dfaAlphabet;
                ushort succ = dfa[row + eol];

                if (dfa[row + end] == 0 || dfa[succ * dfaAlphabet + end] == 0 ||
                    uniqueIds[state] >= uniqueIds[succ])
                {
                    continue;
                }

                ushort newState = CloneState(dfa, succ, dfaAlphabet);
                int newRow = newState * dfaAlphabet;

                for (int i = end; i <= to; ++i)
                    dfa[newRow + i] = dfa[row + i];

                dfa[row + eol] = newState;
            }
        }

        // Compressed: \r and \n are encoded as 0,0x0d (16 bit)
        private static void FixClashes(SortedSet<ushort> eolSet, ushort crId,
            ushort nlId, ushort zeroId, List<ushort> dfa, int dfaAlphabet)
        {
            if (zeroId == Npos) return;

            const int trans = StateIndex.Transitions;
            const int zeros = 1;

            foreach (ushort eol in eolSet)
            {
                int eolRow = eol * dfaAlphabet;
                int row = eolRow;

                // Follow the leading zero bytes to the state that reads the
                // final byte of \r or \n.
                for (int i = 0; i < zeros; ++i)
                    row = dfa[row + trans + zeroId] * dfaAlphabet;

                ushort crState = crId == Npos ? (ushort)0 : dfa[row + trans + crId];
                ushort nlState = nlId == Npos ? (ushort)0 : dfa[row + trans + nlId];

                if (crState == 0 && nlState == 0) continue;

                ushort succ = dfa[eolRow + StateIndex.Eol];

                // Cannot add a zero byte path if one is already there.
                if (dfa[succ * dfaAlphabet + trans + zeroId] != 0)
                    continue;

                ushort newState = CloneState(dfa, succ, dfaAlphabet);
                int prevRow = newState * dfaAlphabet;

                dfa[eolRow + StateIndex.Eol] = newState;

                for (int i = 0; i < zeros; ++i)
                {
                    int next = dfa.Count / dfaAlphabet;

                    if (next >= Npos)
                    {
                        throw new LexertlException("The id_type you have chosen " +
                            "cannot hold all the dfa states.");
                    }

                    dfa.AddRange(new ushort[dfaAlphabet]);
                    dfa[prevRow + trans + zeroId] = (ushort)next;
                    prevRow = next * dfaAlphabet;
                }

                if (crState != 0)
                    dfa[prevRow + trans + crId] = crState;

                if (nlState != 0)
                    dfa[prevRow + trans + nlId] = nlState;
            }
        }

        private static void Create(Internals internals, StateMachine sm,
            List<ushort> features)
        {
            for (int i = 0; i < internals.Dfa.Count; ++i)
                internals.Features |= features[i];

            if (internals.Dfa.Count > 1)
                internals.Features |= (ushort)FeatureBit.MultiState;

            sm.Data.Swap(internals);
        }

        // DFA version
        private static void PartitionCharsets(SortedDictionary<StringToken, ushort> map,
            List<Charset> lhs)
        {
            var rhs = new List<Charset>();

            foreach (var pair in map)
                rhs.Add(new Charset(pair.Key, pair.Value));

            if (rhs.Count == 0) return;

            var overlap = new Charset();

            lhs.Add(rhs[0]);
            rhs.RemoveAt(0);

            while (rhs.Count > 0)
            {
                Charset r = rhs[0];

                rhs.RemoveAt(0);

                int iter = 0;
                int end = lhs.Count;

                while (!r.Empty && iter != end)
                {
                    int lIter = iter;

                    lhs[lIter].Intersect(r, overlap);

                    if (overlap.Empty)
                    {
                        ++iter;
                    }
                    else if (lhs[lIter].Empty)
                    {
                        lhs[lIter] = overlap;
                        overlap = new Charset();
                        ++iter;
                    }
                    else if (r.Empty)
                    {
                        r = overlap;
                        overlap = new Charset();
                        break;
                    }
                    else
                    {
                        lhs.Insert(iter + 1, overlap);
                        overlap = new Charset();
                        iter += 2;
                        end = lhs.Count;
                    }
                }

                if (!r.Empty)
                    lhs.Add(r);
            }
        }

        private static void BuildSetMapping(List<Charset> charsetList,
            Internals internals, int dfaIndex, List<SortedSet<ushort>> setMapping)
        {
            ushort index = 0;

            foreach (Charset cs in charsetList)
            {
                FillLookup(cs.Token, internals.Lookup[dfaIndex], index);

                foreach (ushort i in cs.IndexSet)
                    setMapping[i].Add(index);

                ++index;
            }
        }

        private static void FillLookup(StringToken charset, ushort[] lookup, ushort index)
        {
            foreach (CharRange range in charset.Ranges)
            {
                for (int c = range.First; c <= range.Second; ++c)
                    lookup[c] = (ushort)(index + StateIndex.Transitions);
            }
        }

        private static ushort Closure(List<Node> followpos, List<HashSet<Node>> seenSets,
            List<List<Node>> seenVectors, List<long> hashVector, int size,
            List<ushort> dfa, List<ushort> uniqueIds, int flags, HashSet<ushort> usedIds)
        {
            bool endState = false;
            ushort id = 0;
            ushort userId = Npos;
            // Rule order, so that the earlier rule can win a tie.
            ushort uniqueId = 0;
            ushort nextDfa = 0;
            ushort pushDfa = Npos;
            bool popDfa = false;
            long hash = 0;
            GreedyRepeat greedy = GreedyRepeat.Yes;

            if (followpos.Count == 0) return Npos;

            ushort index = 0;
            var setPtr = new HashSet<Node>(ReferenceEqualityComparer.Instance);
            var vectorPtr = new List<Node>();

            foreach (Node node in followpos)
            {
                // closure_ex
                if (node.EndState)
                {
                    if (!endState)
                    {
                        endState = true;
                        id = node.Id;
                        userId = node.UserId;
                        uniqueId = node.UniqueId;
                        nextDfa = node.NextDfa;
                        pushDfa = node.PushDfa;
                        popDfa = node.PopDfa;
                        greedy = node.Greedy;

                        if ((flags & (int)RegexFlags.AllowSuppressedRules) == 0)
                            usedIds.Add(node.UniqueId);
                    }
                }

                if (setPtr.Add(node))
                {
                    vectorPtr.Add(node);
                    hash += RuntimeHelpers.GetHashCode(node);
                }
            }

            bool found = false;

            for (int i = 0; !found && i < hashVector.Count; ++i)
            {
                found = hashVector[i] == hash && seenSets[i].SetEquals(setPtr);
                ++index;
            }

            if (!found)
            {
                seenSets.Add(setPtr);
                seenVectors.Add(vectorPtr);
                hashVector.Add(hash);
                // unique_ids_[0] is for the jam state...
                uniqueIds.Add(uniqueId);
                // State 0 is the jam state...
                index = (ushort)seenSets.Count;

                int oldSize = dfa.Count;

                dfa.AddRange(new ushort[size]);

                if (endState)
                {
                    dfa[oldSize] |= StateBit.EndState;

                    if (greedy != GreedyRepeat.No)
                        dfa[oldSize] |= StateBit.Greedy;

                    if (popDfa)
                        dfa[oldSize] |= StateBit.PopDfa;

                    dfa[oldSize + StateIndex.Id] = id;
                    dfa[oldSize + StateIndex.UserId] = userId;
                    dfa[oldSize + StateIndex.PushDfa] = pushDfa;
                    dfa[oldSize + StateIndex.NextDfa] = nextDfa;
                }
            }

            return index;
        }

        // DFA version
        private static void BuildEquivList(List<Node> vector,
            List<SortedSet<ushort>> setMapping, List<Equivset> lhs)
        {
            var rhs = new List<Equivset>();

            FillRhsList(vector, setMapping, rhs);

            if (rhs.Count == 0) return;

            var overlap = new Equivset();

            lhs.Add(rhs[0]);
            rhs.RemoveAt(0);

            while (rhs.Count > 0)
            {
                Equivset r = rhs[0];

                rhs.RemoveAt(0);

                int iter = 0;
                int end = lhs.Count;

                while (!r.Empty && iter != end)
                {
                    int lIter = iter;

                    lhs[lIter].Intersect(r, overlap);

                    if (overlap.Empty)
                    {
                        ++iter;
                    }
                    else if (lhs[lIter].Empty)
                    {
                        lhs[lIter] = overlap;
                        overlap = new Equivset();
                        ++iter;
                    }
                    else if (r.Empty)
                    {
                        r = overlap;
                        overlap = new Equivset();
                        break;
                    }
                    else
                    {
                        lhs.Insert(iter + 1, overlap);
                        overlap = new Equivset();
                        iter += 2;
                        end = lhs.Count;
                    }
                }

                if (!r.Empty)
                    lhs.Add(r);
            }
        }

        private static void FillRhsList(List<Node> vector,
            List<SortedSet<ushort>> setMapping, List<Equivset> list)
        {
            foreach (Node node in vector)
            {
                if (!node.EndState)
                {
                    ushort token = node.Token;

                    if (token != Node.NullToken)
                    {
                        if (token == Parser.BolToken || token == Parser.EolToken)
                        {
                            list.Add(new Equivset(new[] { token }, token,
                                node.Greedy, node.Followpos));
                        }
                        else
                        {
                            list.Add(new Equivset(setMapping[token], token,
                                node.Greedy, node.Followpos));
                        }
                    }
                }
            }
        }
    }
}
