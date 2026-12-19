# Lexertl for C#

A C# (.NET 11) port of Ben Hanson's [lexertl17](https://github.com/BenHanson/lexertl17)
lexical analyser generator (Boost Software License 1.0, see `LICENSE_BOOST_1_0.txt`).
The structure follows the C++ headers one-to-one (tokeniser -> parser -> syntax tree ->
DFA generator -> lookup), so behaviour matches the original.

```csharp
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
```

Searching: add `rules.Push("(?s:.)", Rules.Skip)`. Replacing: `Replacer.Replace(input, sm, "rep")`
(also overloads taking `IDictionary<ushort,string>` and `IDictionary<ushort,Func<string,string>>`).
Start states, macros, `{-}`/`{+}`, `^`/`$`, lazy operators, push/pop (`RecursiveMatchResults`),
`Rules.Reverse()` and `StateMachine.Minimise()` all work as in C++.

## Mapping

| C++ | C# |
|---|---|
| `lexertl::rules`, `lexertl::state_machine` | `Rules`, `StateMachine` |
| `lexertl::generator::build` | `Generator.Build` |
| `lexertl::smatch` / `lookup` / `iterator` | `MatchResults` / `Lex.Lookup` / `Lex.Tokens` |
| `recursive_match_results` | `RecursiveMatchResults` |
| `lexertl::replace` | `Replacer.Replace` |
| `std::runtime_error` | `LexertlException` |

Positions in `MatchResults` are indexes into `Input` (`First`, `Second`, `Eoi`) instead of iterators.
`results.View()` gives a `ReadOnlySpan<char>`.

## Differences from the C++ library

* Only the 16-bit (`wchar_t` on Windows / `char16_t`) configuration is ported: input is a .NET
  `string` (UTF-16 code units), ids are `ushort`, and every char is matched as two bytes.
* `\p{...}` / `[[:alpha:]]` etc. use the same Unicode tables (generated from the C++ data by
  `gen_tables.py`), but ranges above U+FFFF are clipped to the BMP (the C++ 16-bit build rejects them).
  A property containing only astral code points is an error.
* Not ported: `generate_cpp` (emits C++), `memory_file`, `stream_shared_iterator`, `utf_iterators`,
  `serialise`, `dot`, `debug`, `sm_to_csm`/char_state_machine, locale support (`imbue`), the 8/32-bit char variants.
