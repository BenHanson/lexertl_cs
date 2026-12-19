using Lexertl;

namespace test
{
    internal class Program
    {
        static void Main(string[] args)
        {
            var rules = new Rules();
            var sm = new StateMachine();

            rules.Push("[0-9]+", 1);
            rules.Push("[a-z]+", 2);
            Generator.Build(rules, sm);

            foreach (var r in Lex.Tokens(sm, "abc012Ad3e4"))
                Console.WriteLine($"Id: {r.Id}, Token: '{r.Str()}'");

            // or, like lexertl::lookup:
            var results = new MatchResults("abc012Ad3e4");

            Console.WriteLine();
            Lex.Lookup(sm, results);

            while (results.Id != 0)
            {
                Console.WriteLine($"Id: {results.Id}, Token: '{results.Str()}'");
                Lex.Lookup(sm, results);
            }
        }
    }
}
