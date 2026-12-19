// Port of lexertl17 parser/parser.hpp (compressed / 16 bit char version).
//
// Every regex is a sequence of sub-regexes. All operators decompose to
// sequence, selection ('|') and iteration ('*'). Regex tokens are stored
// on a stack and a complete handle is reduced when found.
//
// Grammar:
//   <REGEX>      -> <OREXP>
//   <OREXP>      -> <SEQUENCE> | <OREXP>'|'<SEQUENCE>
//   <SEQUENCE>   -> <SUB>
//   <SUB>        -> <EXPRESSION> | <SUB><EXPRESSION>
//   <EXPRESSION> -> <REPEAT>
//   <REPEAT>     -> charset | macro | '('<REGEX>')' | <REPEAT><DUPLICATE>
//   <DUPLICATE>  -> '?' | '??' | '*' | '*?' | '+' | '+?' | '{n[,[m]]}' |
//                   '{n[,[m]]}?'
using System.Collections.Generic;
using System.Text;

namespace Lexertl
{
    internal sealed class Parser
    {
        public const ushort Npos = 0xFFFF;

        private readonly List<Node> _nodePtrVector;
        private readonly SortedDictionary<StringToken, ushort> _charsetMap;
        private readonly Stack<ReToken> _tokenStack = new Stack<ReToken>();
        private readonly Stack<Node> _treeNodeStack = new Stack<Node>();

        public Parser(List<Node> nodePtrVector,
            SortedDictionary<StringToken, ushort> charsetMap)
        {
            _nodePtrVector = nodePtrVector;
            _charsetMap = charsetMap;
        }

        public static ushort BolToken => unchecked((ushort)~1);
        public static ushort EolToken => unchecked((ushort)~2);

        public Node Parse(List<ReToken> regex, ushort id, ushort userId,
            ushort uniqueId, ushort nextDfa, ushort pushDfa, bool popDfa,
            ref ushort crId, ref ushort nlId, bool seenBol)
        {
            int iter = 0;
            int end = regex.Count;

            // There cannot be less than 2 tokens
            ReToken rhsToken = regex[iter++];

            _tokenStack.Push(rhsToken);
            rhsToken = regex[iter];

            if (iter + 1 != end) ++iter;

            do
            {
                ReToken lhsToken = _tokenStack.Peek();
                char action = lhsToken.Precedence(rhsToken.Type);

                switch (action)
                {
                    case '<':
                    case '=':
                        _tokenStack.Push(rhsToken);
                        rhsToken = regex[iter];

                        if (iter + 1 != end) ++iter;

                        break;
                    case '>':
                        Reduce(ref crId, ref nlId);
                        break;
                    default:
                    {
                        var ss = new StringBuilder();

                        ss.Append("A syntax error occurred: '")
                            .Append(lhsToken.PrecedenceString())
                            .Append("' against '")
                            .Append(rhsToken.PrecedenceString())
                            .Append(" in rule id ").Append(id).Append('.');
                        throw new LexertlException(ss.ToString());
                    }
                }
            } while (_tokenStack.Count > 0);

            bool nonGreedy = false;

            foreach (ReToken t in regex)
            {
                if (t.Type == TokenType.AOPT || t.Type == TokenType.AZEROORMORE ||
                    t.Type == TokenType.AONEORMORE || t.Type == TokenType.AREPEATN)
                {
                    nonGreedy = true;
                    break;
                }
            }

            _nodePtrVector.Add(new EndNode(id, userId, uniqueId, nextDfa,
                pushDfa, popDfa, nonGreedy ? GreedyRepeat.No : GreedyRepeat.Yes));

            if (_treeNodeStack.Count > 0)
            {
                Node lhsNode = _treeNodeStack.Pop();
                Node rhsNode = _nodePtrVector[_nodePtrVector.Count - 1];

                _nodePtrVector.Add(new SequenceNode(lhsNode, rhsNode));
            }

            Node root = _nodePtrVector[_nodePtrVector.Count - 1];

            if (seenBol)
                root = FixupBol(root);

            return root;
        }

        private void Reduce(ref ushort crId, ref ushort nlId)
        {
            ReToken rhs;
            var handle = new Stack<ReToken>();
            char action = '\0';

            do
            {
                rhs = _tokenStack.Pop();
                handle.Push(rhs);

                if (_tokenStack.Count > 0)
                {
                    ReToken lhs = _tokenStack.Peek();

                    action = lhs.Precedence(rhs.Type);
                }
            } while (_tokenStack.Count > 0 && action == '=');

            switch (rhs.Type)
            {
                case TokenType.BEGIN:
                    // finished processing so exit
                    break;
                case TokenType.REGEX:
                    // finished parsing, nothing to do
                    break;
                case TokenType.OREXP:
                    Orexp(handle);
                    break;
                case TokenType.SEQUENCE:
                    _tokenStack.Push(new ReToken(TokenType.OREXP));
                    break;
                case TokenType.SUB:
                    Sub(handle);
                    break;
                case TokenType.EXPRESSION:
                    _tokenStack.Push(new ReToken(TokenType.SUB));
                    break;
                case TokenType.REPEAT:
                    Repeat(handle);
                    break;
                case TokenType.BOL:
                    Bol();
                    break;
                case TokenType.EOL:
                    Eol(ref crId, ref nlId);
                    break;
                case TokenType.CHARSET:
                    Charset(handle);
                    break;
                case TokenType.OPENPAREN:
                    OpenParen();
                    break;
                case TokenType.OPT:
                case TokenType.AOPT:
                    Optional(rhs.Type == TokenType.OPT ?
                        GreedyRepeat.Hard : GreedyRepeat.No);
                    _tokenStack.Push(new ReToken(TokenType.DUP));
                    break;
                case TokenType.ZEROORMORE:
                case TokenType.AZEROORMORE:
                    ZeroOrMore(rhs.Type == TokenType.ZEROORMORE ?
                        GreedyRepeat.Hard : GreedyRepeat.No);
                    _tokenStack.Push(new ReToken(TokenType.DUP));
                    break;
                case TokenType.ONEORMORE:
                case TokenType.AONEORMORE:
                    OneOrMore(rhs.Type == TokenType.ONEORMORE ?
                        GreedyRepeat.Hard : GreedyRepeat.No);
                    _tokenStack.Push(new ReToken(TokenType.DUP));
                    break;
                case TokenType.REPEATN:
                case TokenType.AREPEATN:
                    RepeatN(rhs.Type == TokenType.REPEATN ?
                        GreedyRepeat.Hard : GreedyRepeat.No, handle.Peek());
                    _tokenStack.Push(new ReToken(TokenType.DUP));
                    break;
                default:
                    throw new LexertlException("Internal error in regex_parser::reduce.");
            }
        }

        private void Orexp(Stack<ReToken> handle)
        {
            if (handle.Count == 1)
            {
                _tokenStack.Push(new ReToken(TokenType.REGEX));
            }
            else
            {
                PerformOr();
                _tokenStack.Push(new ReToken(TokenType.OREXP));
            }
        }

        private void PerformOr()
        {
            Node rhs = _treeNodeStack.Pop();
            Node lhs = _treeNodeStack.Peek();

            _nodePtrVector.Add(new SelectionNode(lhs, rhs));
            _treeNodeStack.Pop();
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        private void Sub(Stack<ReToken> handle)
        {
            if (handle.Count == 1)
            {
                _tokenStack.Push(new ReToken(TokenType.SEQUENCE));
            }
            else
            {
                // perform join
                Sequence();
                _tokenStack.Push(new ReToken(TokenType.SUB));
            }
        }

        private void Repeat(Stack<ReToken> handle)
        {
            if (handle.Count == 1)
                _tokenStack.Push(new ReToken(TokenType.EXPRESSION));
            else
                _tokenStack.Push(new ReToken(TokenType.REPEAT));
        }

        private void Bol()
        {
            _nodePtrVector.Add(new LeafNode(BolToken, GreedyRepeat.Yes));
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
            _tokenStack.Push(new ReToken(TokenType.REPEAT));
        }

        private void Eol(ref ushort crId, ref ushort nlId)
        {
            ushort tempCrId = Lookup(new StringToken('\r', StringToken.ByteMax));
            ushort tempNlId = Lookup(new StringToken('\n', StringToken.ByteMax));

            if (tempCrId != Npos)
                crId = tempCrId;

            if (tempNlId != Npos)
                nlId = tempNlId;

            _nodePtrVector.Add(new LeafNode(EolToken, GreedyRepeat.Yes));
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
            _tokenStack.Push(new ReToken(TokenType.REPEAT));
        }

        // Compressed: slice the 16 bit char into a sequence of 2 bytes.
        private void Charset(Stack<ReToken> handle)
        {
            ReToken token = handle.Pop();

            CreateSequence(token);
        }

        private void CreateSequence(ReToken token)
        {
            var msbs = new List<StringToken>();
            var lsbs = new List<StringToken>();

            foreach (CharRange range in token.Str.Ranges)
                SliceRange(range, msbs, lsbs);

            PushRanges(msbs, lsbs);

            _tokenStack.Push(new ReToken(TokenType.OPENPAREN));
            _tokenStack.Push(new ReToken(TokenType.REGEX));
            _tokenStack.Push(new ReToken(TokenType.CLOSEPAREN));
        }

        private static StringToken ByteToken(int first, int second)
        {
            return new StringToken(first > second ? second : first,
                first > second ? first : second, StringToken.ByteMax);
        }

        // 16 bit unicode
        private static void SliceRange(CharRange range,
            List<StringToken> msbs, List<StringToken> lsbs)
        {
            int firstMsb = (range.First >> 8) & 0xff;
            int firstLsb = range.First & 0xff;
            int secondMsb = (range.Second >> 8) & 0xff;
            int secondLsb = range.Second & 0xff;

            if (firstMsb == secondMsb)
            {
                InsertRange(firstMsb, firstMsb, firstLsb, secondLsb, msbs, lsbs);
            }
            else
            {
                InsertRange(firstMsb, firstMsb, firstLsb, 0xff, msbs, lsbs);

                if (secondMsb > firstMsb + 1)
                    InsertRange(firstMsb + 1, secondMsb - 1, 0, 0xff, msbs, lsbs);

                InsertRange(secondMsb, secondMsb, 0, secondLsb, msbs, lsbs);
            }
        }

        private static void InsertRange(int first, int second, int first2,
            int second2, List<StringToken> msbs, List<StringToken> lsbs)
        {
            StringToken token = ByteToken(first, second);
            StringToken token2 = ByteToken(first2, second2);
            int index = msbs.FindIndex(t => t.Equals(token));

            if (index < 0)
            {
                msbs.Add(token);
                lsbs.Add(token2);
            }
            else
            {
                lsbs[index].Insert(token2);
            }
        }

        private void PushRanges(List<StringToken> msbs, List<StringToken> lsbs)
        {
            PushRange(msbs[0]);
            PushRange(lsbs[0]);
            Sequence();

            for (int i = 1; i < msbs.Count; ++i)
            {
                PushRange(msbs[i]);
                PushRange(lsbs[i]);
                Sequence();
                PerformOr();
            }
        }

        private void PushRange(StringToken token)
        {
            ushort id = Lookup(token);

            _nodePtrVector.Add(new LeafNode(id, GreedyRepeat.Yes));
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        private ushort Lookup(StringToken charset)
        {
            if (!_charsetMap.TryGetValue(charset, out ushort id))
            {
                if (_charsetMap.Count >= Npos)
                    throw new LexertlException("id_type is not large enough to hold all ids.");

                id = (ushort)_charsetMap.Count;
                _charsetMap.Add(charset.Clone(), id);
            }

            return id;
        }

        private void OpenParen()
        {
            _tokenStack.Push(new ReToken(TokenType.REPEAT));
        }

        private void Sequence()
        {
            Node rhs = _treeNodeStack.Pop();
            Node lhs = _treeNodeStack.Peek();

            _nodePtrVector.Add(new SequenceNode(lhs, rhs));
            _treeNodeStack.Pop();
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        private void Optional(GreedyRepeat greedy)
        {
            // perform ?
            Node lhs = _treeNodeStack.Peek();

            // Don't know if lhs is a leaf_node, so get firstpos.
            foreach (Node node in lhs.Firstpos)
            {
                // These are leaf_nodes!
                node.Greedy = greedy;
            }

            _nodePtrVector.Add(new LeafNode(Node.NullToken, greedy));

            Node rhs = _nodePtrVector[_nodePtrVector.Count - 1];

            _nodePtrVector.Add(new SelectionNode(lhs, rhs));
            _treeNodeStack.Pop();
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        private void ZeroOrMore(GreedyRepeat greedy)
        {
            // perform *
            Node ptr = _treeNodeStack.Peek();

            _nodePtrVector.Add(new IterationNode(ptr, greedy));
            _treeNodeStack.Pop();
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        private void OneOrMore(GreedyRepeat greedy)
        {
            // perform +
            Node lhs = _treeNodeStack.Peek();
            Node copy = lhs.Copy(_nodePtrVector);

            _nodePtrVector.Add(new IterationNode(copy, greedy));

            Node rhs = _nodePtrVector[_nodePtrVector.Count - 1];

            _nodePtrVector.Add(new SequenceNode(lhs, rhs));
            _treeNodeStack.Pop();
            _treeNodeStack.Push(_nodePtrVector[_nodePtrVector.Count - 1]);
        }

        // perform {n[,[m]]}
        // Semantic checks have already been performed.
        // {0,}  = *
        // {0,1} = ?
        // {1,}  = +
        // therefore we do not check for these cases.
        private void RepeatN(GreedyRepeat greedy, ReToken token)
        {
            string str = token.Extra;
            int pos = 0;
            long min = 0;
            bool comma;
            long max = 0;

            while (pos < str.Length && str[pos] >= '0' && str[pos] <= '9')
            {
                min *= 10;
                min += str[pos] - '0';
                ++pos;
            }

            comma = pos < str.Length && str[pos] == ',';

            if (comma) ++pos;

            while (pos < str.Length && str[pos] >= '0' && str[pos] <= '9')
            {
                max *= 10;
                max += str[pos] - '0';
                ++pos;
            }

            if (!(min == 1 && !comma))
            {
                long top = min > 0 ? min : max;

                if (min == 0)
                    Optional(greedy);

                Node prev = _treeNodeStack.Peek().Copy(_nodePtrVector);
                Node curr;

                for (long i = 2; i < top; ++i)
                {
                    curr = prev.Copy(_nodePtrVector);
                    _treeNodeStack.Push(prev);
                    Sequence();
                    prev = curr;
                }

                if (comma && min > 0)
                {
                    if (min > 1)
                    {
                        curr = prev.Copy(_nodePtrVector);
                        _treeNodeStack.Push(prev);
                        Sequence();
                        prev = curr;
                    }

                    if (comma && max != 0)
                    {
                        _treeNodeStack.Push(prev);
                        Optional(greedy);
                        prev = _treeNodeStack.Pop();

                        long count = max - min;

                        for (long i = 1; i < count; ++i)
                        {
                            curr = prev.Copy(_nodePtrVector);
                            _treeNodeStack.Push(prev);
                            Sequence();
                            prev = curr;
                        }
                    }
                    else
                    {
                        _treeNodeStack.Push(prev);
                        ZeroOrMore(greedy);
                        prev = _treeNodeStack.Pop();
                    }
                }

                _treeNodeStack.Push(prev);
                Sequence();
            }
        }

        private Node FixupBol(Node root)
        {
            bool found = false;

            foreach (Node node in root.Firstpos)
            {
                found = !node.EndState && node.Token == BolToken;

                if (found) break;
            }

            if (!found)
            {
                _nodePtrVector.Add(new LeafNode(BolToken, GreedyRepeat.Yes));

                Node lhs = _nodePtrVector[_nodePtrVector.Count - 1];

                _nodePtrVector.Add(new LeafNode(Node.NullToken, GreedyRepeat.Yes));

                Node rhs = _nodePtrVector[_nodePtrVector.Count - 1];

                _nodePtrVector.Add(new SelectionNode(lhs, rhs));
                lhs = _nodePtrVector[_nodePtrVector.Count - 1];

                _nodePtrVector.Add(new SequenceNode(lhs, root));
                root = _nodePtrVector[_nodePtrVector.Count - 1];
            }

            return root;
        }
    }
}
