// Port of lexertl17 parser/tree/*.hpp (the regex syntax tree).
using System.Collections.Generic;

namespace Lexertl
{
    internal enum NodeType { Leaf, Sequence, Selection, Iteration, End }

    internal abstract class Node
    {
        public const ushort NullToken = 0xFFFF;

        private readonly List<Node> _firstpos = new List<Node>();
        private readonly List<Node> _lastpos = new List<Node>();

        public bool Nullable { get; }

        protected Node(bool nullable = false)
        {
            Nullable = nullable;
        }

        public void AppendFirstpos(List<Node> firstpos) => firstpos.AddRange(_firstpos);
        public void AppendLastpos(List<Node> lastpos) => lastpos.AddRange(_lastpos);

        public virtual void AppendFollowpos(List<Node> followpos) =>
            throw new LexertlException("Internal error node::append_followpos().");

        public Node Copy(List<Node> nodePtrVector)
        {
            var nodeStack = new Stack<Node>();
            var performOpStack = new Stack<bool>();
            bool down = true;
            var newNodeStack = new Stack<Node>();

            nodeStack.Push(this);

            while (nodeStack.Count > 0)
            {
                while (down)
                    down = nodeStack.Peek().Traverse(nodeStack, performOpStack);

                while (!down && nodeStack.Count > 0)
                {
                    Node top = nodeStack.Peek();

                    top.CopyNode(nodePtrVector, newNodeStack, performOpStack, ref down);

                    if (!down) nodeStack.Pop();
                }
            }

            return newNodeStack.Pop();
        }

        public abstract NodeType WhatType { get; }
        public abstract bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack);

        public List<Node> Firstpos => _firstpos;
        public List<Node> Lastpos => _lastpos;

        public virtual bool EndState => false;
        public virtual ushort Id => throw new LexertlException("Internal error node::id().");
        public virtual ushort UserId => throw new LexertlException("Internal error node::user_id().");
        public virtual ushort UniqueId => throw new LexertlException("Internal error node::unique_id().");
        public virtual ushort NextDfa => throw new LexertlException("Internal error node::next_dfa().");
        public virtual ushort PushDfa => throw new LexertlException("Internal error node::push_dfa().");
        public virtual bool PopDfa => throw new LexertlException("Internal error node::pop_dfa().");
        public virtual ushort Token => throw new LexertlException("Internal error node::token().");

        public virtual GreedyRepeat Greedy
        {
            get => throw new LexertlException("Internal error node::greedy().");
            set => throw new LexertlException("Internal error node::greedy(bool).");
        }

        public virtual List<Node> Followpos =>
            throw new LexertlException("Internal error node::followpos().");

        protected abstract void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down);
    }

    internal sealed class LeafNode : Node
    {
        private readonly ushort _token;
        private GreedyRepeat _greedy;
        private readonly List<Node> _followpos = new List<Node>();

        public LeafNode(ushort token, GreedyRepeat greedy) : base(token == NullToken)
        {
            _token = token;
            _greedy = greedy;

            if (!Nullable)
            {
                Firstpos.Add(this);
                Lastpos.Add(this);
            }
        }

        public override void AppendFollowpos(List<Node> followpos) =>
            _followpos.AddRange(followpos);

        public override NodeType WhatType => NodeType.Leaf;

        public override bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack) => false;

        public override ushort Token => _token;

        public override GreedyRepeat Greedy
        {
            get => _greedy;
            set
            {
                if (_greedy != GreedyRepeat.Hard)
                    _greedy = value;
            }
        }

        public override List<Node> Followpos => _followpos;

        protected override void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down)
        {
            var n = new LeafNode(_token, _greedy);

            nodePtrVector.Add(n);
            newNodeStack.Push(n);
        }
    }

    internal sealed class SelectionNode : Node
    {
        private readonly Node _left;
        private readonly Node _right;

        public SelectionNode(Node left, Node right) :
            base(left.Nullable || right.Nullable)
        {
            _left = left;
            _right = right;
            _left.AppendFirstpos(Firstpos);
            _right.AppendFirstpos(Firstpos);
            _left.AppendLastpos(Lastpos);
            _right.AppendLastpos(Lastpos);
        }

        public override NodeType WhatType => NodeType.Selection;

        public override bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack)
        {
            performOpStack.Push(true);

            switch (_right.WhatType)
            {
                case NodeType.Sequence:
                case NodeType.Selection:
                case NodeType.Iteration:
                    performOpStack.Push(false);
                    break;
            }

            nodeStack.Push(_right);
            nodeStack.Push(_left);
            return true;
        }

        protected override void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down)
        {
            if (performOpStack.Peek())
            {
                Node rhs = newNodeStack.Pop();
                Node lhs = newNodeStack.Peek();
                var n = new SelectionNode(lhs, rhs);

                nodePtrVector.Add(n);
                newNodeStack.Pop();
                newNodeStack.Push(n);
            }
            else
            {
                down = true;
            }

            performOpStack.Pop();
        }
    }

    internal sealed class SequenceNode : Node
    {
        private readonly Node _left;
        private readonly Node _right;

        public SequenceNode(Node left, Node right) :
            base(left.Nullable && right.Nullable)
        {
            _left = left;
            _right = right;
            _left.AppendFirstpos(Firstpos);

            if (_left.Nullable)
                _right.AppendFirstpos(Firstpos);

            if (_right.Nullable)
                _left.AppendLastpos(Lastpos);

            _right.AppendLastpos(Lastpos);

            List<Node> lastpos = _left.Lastpos;
            List<Node> firstpos = _right.Firstpos;

            foreach (Node node in lastpos)
                node.AppendFollowpos(firstpos);
        }

        public override NodeType WhatType => NodeType.Sequence;

        public override bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack)
        {
            performOpStack.Push(true);

            switch (_right.WhatType)
            {
                case NodeType.Sequence:
                case NodeType.Selection:
                case NodeType.Iteration:
                    performOpStack.Push(false);
                    break;
            }

            nodeStack.Push(_right);
            nodeStack.Push(_left);
            return true;
        }

        protected override void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down)
        {
            if (performOpStack.Peek())
            {
                Node rhs = newNodeStack.Pop();
                Node lhs = newNodeStack.Peek();
                var n = new SequenceNode(lhs, rhs);

                nodePtrVector.Add(n);
                newNodeStack.Pop();
                newNodeStack.Push(n);
            }
            else
            {
                down = true;
            }

            performOpStack.Pop();
        }
    }

    internal sealed class IterationNode : Node
    {
        private readonly Node _next;
        private readonly GreedyRepeat _greedy;

        public IterationNode(Node next, GreedyRepeat greedy) : base(true)
        {
            _next = next;
            _greedy = greedy;
            _next.AppendFirstpos(Firstpos);
            _next.AppendLastpos(Lastpos);

            foreach (Node node in Lastpos)
                node.AppendFollowpos(Firstpos);

            foreach (Node node in Firstpos)
                node.Greedy = greedy;
        }

        public override NodeType WhatType => NodeType.Iteration;

        public override bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack)
        {
            performOpStack.Push(true);
            nodeStack.Push(_next);
            return true;
        }

        protected override void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down)
        {
            if (performOpStack.Peek())
            {
                Node ptr = newNodeStack.Pop();
                var n = new IterationNode(ptr, _greedy);

                nodePtrVector.Add(n);
                newNodeStack.Push(n);
            }
            else
            {
                down = true;
            }

            performOpStack.Pop();
        }
    }

    internal sealed class EndNode : Node
    {
        private readonly ushort _id;
        private readonly ushort _userId;
        private readonly ushort _uniqueId;
        private readonly ushort _nextDfa;
        private readonly ushort _pushDfa;
        private readonly bool _popDfa;
        private readonly GreedyRepeat _greedy;
        private readonly List<Node> _followpos = new List<Node>();

        public EndNode(ushort id, ushort userId, ushort uniqueId, ushort nextDfa,
            ushort pushDfa, bool popDfa, GreedyRepeat greedy) : base(false)
        {
            _id = id;
            _userId = userId;
            _uniqueId = uniqueId;
            _nextDfa = nextDfa;
            _pushDfa = pushDfa;
            _popDfa = popDfa;
            _greedy = greedy;
            Firstpos.Add(this);
            Lastpos.Add(this);
        }

        public override NodeType WhatType => NodeType.End;

        public override bool Traverse(Stack<Node> nodeStack, Stack<bool> performOpStack) => false;

        public override GreedyRepeat Greedy
        {
            get => _greedy;
            set => throw new LexertlException("Internal error node::greedy(bool).");
        }

        // _followpos is always empty..!
        public override List<Node> Followpos => _followpos;

        public override bool EndState => true;
        public override ushort Id => _id;
        public override ushort UserId => _userId;
        public override ushort UniqueId => _uniqueId;
        public override ushort NextDfa => _nextDfa;
        public override ushort PushDfa => _pushDfa;
        public override bool PopDfa => _popDfa;

        protected override void CopyNode(List<Node> nodePtrVector,
            Stack<Node> newNodeStack, Stack<bool> performOpStack, ref bool down)
        {
            // Nothing to do, as end_nodes are not copied.
        }
    }
}
