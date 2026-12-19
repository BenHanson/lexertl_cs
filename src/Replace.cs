// Port of lexertl17 replace.hpp (string overloads)
using System;
using System.Collections.Generic;
using System.Text;

namespace Lexertl
{
    public static class Replacer
    {
        /// <summary>Replaces every match (but not unrecognised text) with fmt.</summary>
        public static string Replace(string input, StateMachine sm, string fmt)
        {
            var ret = new StringBuilder();
            int last = 0;
            var results = new MatchResults(input);

            Lex.Lookup(sm, results);

            while (results.Id != 0)
            {
                // A char that matches no rule is reported with id npos();
                // that is not a match, so it is left alone.
                if (results.Id != MatchResults.Npos)
                {
                    ret.Append(input, last, results.First - last);
                    ret.Append(fmt);
                    last = results.Second;
                }

                Lex.Lookup(sm, results);
            }

            ret.Append(input, last, results.First - last);
            return ret.ToString();
        }

        /// <summary>Replaces each token with the text mapped to its id (unmapped tokens are kept).</summary>
        public static string Replace(string input, StateMachine sm,
            IDictionary<ushort, string> fmt)
        {
            return Replace(input, sm, (id, text) =>
                fmt.TryGetValue(id, out string? s) ? s : text);
        }

        /// <summary>Replaces each token with the result of the function mapped to its id.</summary>
        public static string Replace(string input, StateMachine sm,
            IDictionary<ushort, Func<string, string>> fmt)
        {
            return Replace(input, sm, (id, text) =>
                fmt.TryGetValue(id, out var f) ? f(text) : text);
        }

        private static string Replace(string input, StateMachine sm,
            Func<ushort, string, string> map)
        {
            var ret = new StringBuilder();
            int last = 0;
            var results = new MatchResults(input);

            Lex.Lookup(sm, results);

            while (results.Id != 0)
            {
                ret.Append(input, last, results.First - last);
                ret.Append(map(results.Id, results.Str()));
                last = results.Second;
                Lex.Lookup(sm, results);
            }

            ret.Append(input, last, results.First - last);
            return ret.ToString();
        }
    }
}
