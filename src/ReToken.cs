// Port of lexertl17 re_token.hpp
namespace Lexertl
{
    // Note that tokens following END are never seen by the parser.
    internal enum TokenType
    {
        BEGIN, REGEX, OREXP, SEQUENCE, SUB, EXPRESSION, REPEAT,
        DUP, OR, CHARSET, BOL, EOL, MACRO, OPENPAREN, CLOSEPAREN, OPT, AOPT,
        ZEROORMORE, AZEROORMORE, ONEORMORE, AONEORMORE, REPEATN, AREPEATN,
        END, DIFF
    }

    internal sealed class ReToken
    {
        public TokenType Type;
        public string Extra = "";
        public StringToken Str = new StringToken();

        public ReToken(TokenType type = TokenType.BEGIN)
        {
            Type = type;
        }

        public void Clear()
        {
            Type = TokenType.BEGIN;
            Extra = "";
            Str = new StringToken();
        }

        /// <summary>Deep copy (tokens are value types in the C++ original).</summary>
        public ReToken Clone()
        {
            return new ReToken(Type) { Extra = Extra, Str = Str.Clone() };
        }

        public void Swap(ReToken rhs)
        {
            var t = Type; Type = rhs.Type; rhs.Type = t;
            var e = Extra; Extra = rhs.Extra; rhs.Extra = e;
            Str.Swap(rhs.Str);
        }

        private const int Size = (int)TokenType.END + 1;

        // Rows/columns: BEGIN, REGEX, OREXP, SEQUENCE, SUB, EXPRESSION,
        // REPEAT, DUP, '|', CHARSET, '^', '$', MACRO, '(', ')', '?', '??',
        // '*', '*?', '+', '+?', '{n[,m]}', '{n[,m]}?', END
        private static readonly string[] PrecedenceTable =
        {
            " <<<<<<  <<<<<         >",
            "              =        >",
            "        =>>>> >        >",
            "        >>>>> >        >",
            "     =< ><<<<<>        >",
            "        >>>>>>>        >",
            "       =>>>>>>><<<<<<<<>",
            "        >>>>>>>        >",
            "   =<<<  <<<<<          ",
            "        >>>>>>>>>>>>>>>>",
            "        >>>>>>>>>>>>>>>>",
            "        >>>>>>>>>>>>>>>>",
            "        >>>>>>>>>>>>>>>>",
            " =<<<<<  <<<<<          ",
            "        >>>>>>>>>>>>>>>>",
            "        >>>>>>><       >",
            "        >>>>>>>        >",
            "        >>>>>>><       >",
            "        >>>>>>>        >",
            "        >>>>>>><       >",
            "        >>>>>>>        >",
            "        >>>>>>><       >",
            "        >>>>>>>        >",
            "                        ",
        };

        /// <summary>
        /// Operator precedence relation of this token (lhs) against type
        /// (rhs): '&lt;', '=', '&gt;' or ' ' (syntax error).
        /// </summary>
        public char Precedence(TokenType type)
        {
            return PrecedenceTable[(int)Type][(int)type];
        }

        private static readonly string[] PrecedenceStrings =
        {
            "BEGIN", "REGEX", "OREXP", "SEQUENCE", "SUB", "EXPRESSION",
            "REPEAT", "DUPLICATE", "|", "CHARSET", "^", "$", "MACRO",
            "(", ")", "?", "??", "*", "*?", "+", "+?", "{n[,[m]]}",
            "{n[,[m]]}?", "END"
        };

        public string PrecedenceString() => PrecedenceStrings[(int)Type];
    }
}
