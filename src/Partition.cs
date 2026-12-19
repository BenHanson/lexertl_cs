// Port of lexertl17 partition/charset.hpp and partition/equivset.hpp
using System.Collections.Generic;

namespace Lexertl
{
    internal sealed class Charset
    {
        public StringToken Token = new StringToken(StringToken.ByteMax);
        public SortedSet<ushort> IndexSet = new SortedSet<ushort>();

        public Charset()
        {
        }

        public Charset(StringToken token, ushort index)
        {
            Token = token.Clone();
            IndexSet.Add(index);
        }

        public bool Empty => Token.Empty && IndexSet.Count == 0;

        public void Intersect(Charset rhs, Charset overlap)
        {
            Token.Intersect(rhs.Token, overlap.Token);

            if (!overlap.Token.Empty)
            {
                overlap.IndexSet.UnionWith(IndexSet);
                overlap.IndexSet.UnionWith(rhs.IndexSet);

                if (Token.Empty)
                    IndexSet.Clear();

                if (rhs.Token.Empty)
                    rhs.IndexSet.Clear();
            }
        }
    }

    internal sealed class Equivset
    {
        public List<ushort> IndexVector = new List<ushort>();
        public ushort Id;
        public GreedyRepeat Greedy = GreedyRepeat.Yes;
        public List<Node> Followpos = new List<Node>();

        public Equivset()
        {
        }

        public Equivset(IEnumerable<ushort> indexSet, ushort id,
            GreedyRepeat greedy, List<Node> followpos)
        {
            IndexVector = new List<ushort>(indexSet);
            Id = id;
            Greedy = greedy;
            Followpos = new List<Node>(followpos);
        }

        public bool Empty => IndexVector.Count == 0 && Followpos.Count == 0;

        public void Intersect(Equivset rhs, Equivset overlap)
        {
            IntersectIndexes(rhs.IndexVector, overlap.IndexVector);

            if (overlap.IndexVector.Count > 0)
            {
                // Note that the LHS takes priority in order to
                // respect rule ordering priority in the lex spec.
                overlap.Id = Id;
                ProcessGreedy(rhs, overlap);
                overlap.Followpos = new List<Node>(Followpos);

                foreach (Node node in rhs.Followpos)
                {
                    if (!overlap.Followpos.Contains(node))
                        overlap.Followpos.Add(node);
                }

                if (IndexVector.Count == 0)
                    Followpos.Clear();

                if (rhs.IndexVector.Count == 0)
                    rhs.Followpos.Clear();
            }
        }

        private void ProcessGreedy(Equivset rhs, Equivset overlap)
        {
            if (Greedy == GreedyRepeat.No)
            {
                if (rhs.Greedy == GreedyRepeat.Hard)
                    overlap.Greedy = rhs.Greedy;
                else
                    overlap.Greedy = Greedy;
            }
            else
            {
                overlap.Greedy = Greedy;
            }
        }

        // Both index vectors are sorted (they originate from sets).
        private void IntersectIndexes(List<ushort> rhs, List<ushort> overlap)
        {
            int l = 0;
            int r = 0;

            while (l < IndexVector.Count && r < rhs.Count)
            {
                if (IndexVector[l] < rhs[r])
                {
                    ++l;
                }
                else if (rhs[r] < IndexVector[l])
                {
                    ++r;
                }
                else
                {
                    overlap.Add(IndexVector[l]);
                    ++l;
                    ++r;
                }
            }

            if (overlap.Count > 0)
            {
                Remove(overlap, IndexVector);
                Remove(overlap, rhs);
            }
        }

        private static void Remove(List<ushort> source, List<ushort> dest)
        {
            var set = new HashSet<ushort>(source);

            dest.RemoveAll(x => set.Contains(x));
        }
    }
}
