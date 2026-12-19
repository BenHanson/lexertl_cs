// Port of lexertl17 enums.hpp / enum_operator.hpp / runtime_error.hpp
using System;

namespace Lexertl
{
    /// <summary>Regex flags (bit mask).</summary>
    [Flags]
    public enum RegexFlags
    {
        None = 0,
        Icase = 1,
        DotNotNewline = 2,
        DotNotCrLf = 4,
        SkipWs = 8,
        MatchZeroLen = 16,
        AllowSuppressedRules = 32,
    }

    /// <summary>Rule feature flags.</summary>
    [Flags]
    public enum FeatureBit
    {
        None = 0,
        Bol = 1,
        Eol = 2,
        Skip = 4,
        Again = 8,
        MultiState = 16,
        Recursive = 32,
        Advance = 64,
    }

    /// <summary>Layout of a DFA row (the transitions follow the header).</summary>
    internal static class StateIndex
    {
        public const int EndState = 0, Id = 1, UserId = 2, PushDfa = 3,
            NextDfa = 4, Eol = 5, DeadState = 6, Transitions = 7;
    }

    /// <summary>End state flags.</summary>
    internal static class StateBit
    {
        public const int EndState = 1, Greedy = 2, PopDfa = 4;
    }

    internal enum GreedyRepeat { No, Yes, Hard }

    /// <summary>Thrown for any regex / rule / generator error.</summary>
    public class LexertlException : Exception
    {
        public LexertlException(string message) : base(message) { }
    }
}
