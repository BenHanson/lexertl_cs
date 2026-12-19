// Port of lexertl17 string_token.hpp (sets of character ranges).
using System;
using System.Collections.Generic;

namespace Lexertl
{
    internal struct CharRange
    {
        public int First;
        public int Second;

        public CharRange(int first, int second)
        {
            First = first;
            Second = second;
        }
    }

    /// <summary>
    /// An ordered, normalised set of inclusive character ranges.
    /// MaxVal is 0xFFFF for regex (UTF-16) characters and 0xFF for the
    /// byte alphabet of the generated state machine.
    /// </summary>
    internal sealed class StringToken : IComparable<StringToken>, IEquatable<StringToken>
    {
        public const int CharMax = 0xFFFF;
        public const int ByteMax = 0xFF;

        public List<CharRange> Ranges = new List<CharRange>();
        public readonly int MaxVal;

        public StringToken(int maxVal = CharMax)
        {
            MaxVal = maxVal;
        }

        public StringToken(int ch, int maxVal) : this(maxVal)
        {
            Insert(new CharRange(ch, ch));
        }

        public StringToken(int first, int second, int maxVal) : this(maxVal)
        {
            Insert(new CharRange(first, second));
        }

        public StringToken Clone()
        {
            var t = new StringToken(MaxVal);
            t.Ranges = new List<CharRange>(Ranges);
            return t;
        }

        public void Clear() => Ranges.Clear();
        public bool Empty => Ranges.Count == 0;
        public int Size => Ranges.Count;

        public bool Any => Ranges.Count == 1 && Ranges[0].First == 0 &&
            Ranges[0].Second == MaxVal;

        public bool Negatable()
        {
            long size = 0;

            foreach (var r in Ranges)
                size += (long)r.Second + 1 - r.First;

            return size > MaxVal / 2;
        }

        public void Swap(StringToken rhs)
        {
            var tmp = Ranges;
            Ranges = rhs.Ranges;
            rhs.Ranges = tmp;
        }

        public void Insert(StringToken rhs)
        {
            foreach (var r in rhs.Ranges.ToArray())
                Insert(r);
        }

        /// <summary>Inserts a range (merging neighbours); returns the index it ended up at.</summary>
        public int Insert(CharRange rhs)
        {
            bool insert = true;
            int iter = 0;
            int end = Ranges.Count;
            int eraseIter = end;

            while (iter != end)
            {
                var cur = Ranges[iter];

                if (rhs.First > cur.Second)
                {
                    // follows current item
                    if (rhs.First == cur.Second + 1)
                    {
                        // Auto normalise
                        rhs.First = cur.First;
                    }
                    else
                    {
                        ++iter;
                        continue;
                    }
                }
                else if (rhs.Second < cur.First)
                {
                    // Precedes current item
                    if (rhs.Second == cur.First - 1)
                    {
                        rhs.Second = cur.Second;
                    }
                    else
                    {
                        // insert here
                        break;
                    }
                }
                else
                {
                    if (rhs.First < cur.First)
                    {
                        // overlap (under)
                        if (rhs.Second < cur.Second)
                            rhs.Second = cur.Second;
                    }
                    else if (rhs.Second > cur.Second)
                    {
                        // overlap (over)
                        if (rhs.First > cur.First)
                            rhs.First = cur.First;
                    }
                    else
                    {
                        // subset
                        insert = false;
                        iter = Ranges.Count;
                        break;
                    }
                }

                if (eraseIter == end)
                    eraseIter = iter;

                ++iter;
            }

            if (eraseIter != end)
            {
                if (insert)
                {
                    // Re-use obsolete location
                    Ranges[eraseIter] = rhs;
                    ++eraseIter;
                }

                Ranges.RemoveRange(eraseIter, iter - eraseIter);
                iter = eraseIter;
            }
            else if (insert)
            {
                Ranges.Insert(iter, rhs);
            }

            return iter;
        }

        public void Negate()
        {
            int next = 0;
            int max = MaxVal;
            var temp = new StringToken(MaxVal);
            bool finished = false;

            foreach (var r in Ranges)
            {
                if (next < r.First)
                    temp.Insert(new CharRange(next, r.First - 1));

                if (r.Second < max)
                {
                    next = r.Second + 1;
                }
                else
                {
                    finished = true;
                    break;
                }
            }

            if (!finished)
                temp.Insert(new CharRange(next, max));

            Swap(temp);
        }

        public void Intersect(StringToken rhs, StringToken overlap)
        {
            int lhsIter = 0;
            int lhsEnd = Ranges.Count;
            int rhsIter = 0;
            int rhsEnd = rhs.Ranges.Count;

            while (lhsIter != lhsEnd && rhsIter != rhsEnd)
            {
                var l = Ranges[lhsIter];
                var r = rhs.Ranges[rhsIter];

                if (r.First > l.Second)
                {
                    ++lhsIter;
                }
                else if (r.Second < l.First)
                {
                    ++rhsIter;
                }
                else
                {
                    var range = new CharRange(
                        r.First > l.First ? r.First : l.First,
                        r.Second < l.Second ? r.Second : l.Second);

                    Adjust(range, this, ref lhsIter, ref lhsEnd);
                    Adjust(range, rhs, ref rhsIter, ref rhsEnd);
                    overlap.Insert(range);
                }
            }
        }

        public void Remove(StringToken rhs)
        {
            int lhsIter = 0;
            int lhsEnd = Ranges.Count;
            int rhsIter = 0;
            int rhsEnd = rhs.Ranges.Count;

            while (lhsIter != lhsEnd && rhsIter != rhsEnd)
            {
                var l = Ranges[lhsIter];
                var r = rhs.Ranges[rhsIter];

                if (r.First > l.Second)
                {
                    ++lhsIter;
                }
                else if (r.Second < l.First)
                {
                    ++rhsIter;
                }
                else
                {
                    var range = new CharRange(
                        r.First > l.First ? r.First : l.First,
                        r.Second < l.Second ? r.Second : l.Second);

                    Adjust(range, this, ref lhsIter, ref lhsEnd);
                }
            }
        }

        private static void Adjust(CharRange range, StringToken token,
            ref int iter, ref int end)
        {
            var cur = token.Ranges[iter];

            if (range.First > cur.First)
            {
                int second = cur.Second;

                cur.Second = range.First - 1;
                token.Ranges[iter] = cur;

                if (range.Second < second)
                {
                    iter = token.Insert(new CharRange(range.Second + 1, second));
                    end = token.Ranges.Count;
                }
            }
            else if (range.Second < cur.Second)
            {
                cur.First = range.Second + 1;
                token.Ranges[iter] = cur;
            }
            else
            {
                token.Ranges.RemoveAt(iter);
                end = token.Ranges.Count;
            }
        }

        public int CompareTo(StringToken? other)
        {
            int n = Math.Min(Ranges.Count, other is null ? 0 : other.Ranges.Count);

            for (int i = 0; i < n; ++i)
            {
                var a = Ranges[i];
                var b = other is null ? new CharRange() : other.Ranges[i];

                if (a.First != b.First) return a.First < b.First ? -1 : 1;
                if (a.Second != b.Second) return a.Second < b.Second ? -1 : 1;
            }

            return Ranges.Count.CompareTo(other is null ? 0 : other.Ranges.Count);
        }

        public bool Equals(StringToken? other) =>
            other != null && CompareTo(other) == 0;

        public override bool Equals(object? obj) => Equals(obj as StringToken);

        public override int GetHashCode()
        {
            int h = 17;

            foreach (var r in Ranges)
                h = h * 31 + r.First * 65537 + r.Second;

            return h;
        }
    }
}
