// Port of lang-core/src/parser/expressions.ts @ d347e54
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Pratt (top-down operator precedence) expression parser.</summary>
    public static class Expressions
    {
        // Precedence levels (spec section 2.11)
        private const int PrecTernary = 1;
        private const int PrecOr = 2;
        private const int PrecAnd = 3;
        private const int PrecEq = 4;
        private const int PrecCmp = 5;
        private const int PrecAdd = 6;
        private const int PrecMul = 7;
        private const int PrecUnary = 8;
        private const int PrecMember = 9;

        /// <summary>Parse a token list into an AST node.</summary>
        public static AstNode ParseExpression(List<Token> tokens)
        {
            return new P(tokens).ParseExpr(0);
        }

        /// <summary>A field name read from a token: Ident/Type/Str/Num as text, $name without the $.</summary>
        private static string TokenText(Token tok)
        {
            if (tok.V is double d) return Ecma.NumberToString(d);
            return tok.V as string ?? "";
        }

        private sealed class P
        {
            private readonly List<Token> _tokens;
            private int _pos;

            public P(List<Token> tokens)
            {
                _tokens = tokens;
            }

            private Token Cur() => _pos < _tokens.Count ? _tokens[_pos] : Token.Eof;

            private Token PeekAt(int i) => i < _tokens.Count ? _tokens[i] : null;

            private Token Adv()
            {
                var tok = Cur();
                _pos++;
                return tok;
            }

            private void Eat(T kind)
            {
                if (Cur().T == kind) _pos++;
            }

            private static int GetInfixPrec(Token tok)
            {
                switch (tok.T)
                {
                    case T.Question: return PrecTernary;
                    case T.Or: return PrecOr;
                    case T.And: return PrecAnd;
                    case T.EqEq:
                    case T.NotEq: return PrecEq;
                    case T.Greater:
                    case T.Less:
                    case T.GreaterEq:
                    case T.LessEq: return PrecCmp;
                    case T.Plus:
                    case T.Minus: return PrecAdd;
                    case T.Star:
                    case T.Slash:
                    case T.Percent: return PrecMul;
                    case T.Dot:
                    case T.LBrack: return PrecMember;
                    default: return 0;
                }
            }

            public AstNode ParseExpr(int minPrec)
            {
                var left = ParsePrefix();
                while (GetInfixPrec(Cur()) > minPrec) left = ParseInfix(left);
                return left;
            }

            private AstNode ParsePrefix()
            {
                var tok = Cur();
                switch (tok.T)
                {
                    case T.Str:
                        Adv();
                        return new StrNode((string)tok.V);
                    case T.Num:
                        Adv();
                        return new NumNode((double)tok.V);
                    case T.True:
                        Adv();
                        return new BoolNode(true);
                    case T.False:
                        Adv();
                        return new BoolNode(false);
                    case T.Null:
                        Adv();
                        return NullNode.Instance;
                    case T.LBrack:
                        return ParseArr();
                    case T.LBrace:
                        return ParseObj();
                    case T.StateVar:
                    {
                        var name = (string)tok.V;
                        Adv();
                        // Assignment: $var = expr (Equals, not EqEq)
                        if (Cur().T == T.Equals)
                        {
                            Adv();
                            var value = ParseExpr(0);
                            return new AssignNode { Target = name, Value = value };
                        }
                        return new StateRefNode(name);
                    }
                    case T.Type:
                    {
                        var name = (string)tok.V;
                        // Builtins (Count, Each, Set, Run, ...) require the @ prefix; only Action is exempt
                        var next = PeekAt(_pos + 1);
                        if (next != null && next.T == T.LParen && (!Builtins.IsBuiltin(name) || name == "Action"))
                            return ParseComp();
                        Adv();
                        return new RefNode(name);
                    }
                    case T.BuiltinCall:
                    {
                        var next = PeekAt(_pos + 1);
                        if (next != null && next.T == T.LParen)
                        {
                            var call = (CompNode)ParseComp();
                            if (!Builtins.IsBuiltin(call.Name)) call.Fn = true;
                            return call;
                        }
                        Adv();
                        return new RefNode((string)tok.V);
                    }
                    case T.Ident:
                        Adv();
                        return new RefNode((string)tok.V);
                    case T.Not:
                        Adv();
                        return new UnaryOpNode { Op = "!", Operand = ParseExpr(PrecUnary) };
                    case T.Minus:
                        Adv();
                        return new UnaryOpNode { Op = "-", Operand = ParseExpr(PrecUnary) };
                    case T.LParen:
                    {
                        Adv();
                        var inner = ParseExpr(0);
                        Eat(T.RParen);
                        return inner;
                    }
                    default:
                        // Unknown token: skip and return Null
                        Adv();
                        return NullNode.Instance;
                }
            }

            private BinOpNode Bin(string op, AstNode left, int prec)
            {
                Adv();
                return new BinOpNode { Op = op, Left = left, Right = ParseExpr(prec) };
            }

            private AstNode ParseInfix(AstNode left)
            {
                var tok = Cur();
                switch (tok.T)
                {
                    case T.Plus: return Bin("+", left, PrecAdd);
                    case T.Minus: return Bin("-", left, PrecAdd);
                    case T.Star: return Bin("*", left, PrecMul);
                    case T.Slash: return Bin("/", left, PrecMul);
                    case T.Percent: return Bin("%", left, PrecMul);
                    case T.EqEq: return Bin("==", left, PrecEq);
                    case T.NotEq: return Bin("!=", left, PrecEq);
                    case T.Greater: return Bin(">", left, PrecCmp);
                    case T.Less: return Bin("<", left, PrecCmp);
                    case T.GreaterEq: return Bin(">=", left, PrecCmp);
                    case T.LessEq: return Bin("<=", left, PrecCmp);
                    case T.And: return Bin("&&", left, PrecAnd);
                    case T.Or: return Bin("||", left, PrecOr);
                    case T.Question:
                    {
                        // Ternary: cond ? then : else (right-associative)
                        Adv();
                        var then = ParseExpr(0);
                        Eat(T.Colon);
                        var els = ParseExpr(0);
                        return new TernaryNode { Cond = left, Then = then, Else = els };
                    }
                    case T.Dot:
                    {
                        Adv();
                        var fieldTok = Cur();
                        string field;
                        if (fieldTok.T == T.Ident || fieldTok.T == T.Type || fieldTok.T == T.Str || fieldTok.T == T.Num)
                        {
                            Adv();
                            field = TokenText(fieldTok);
                        }
                        else if (fieldTok.T == T.StateVar)
                        {
                            Adv();
                            field = ((string)fieldTok.V).Substring(1);
                        }
                        else
                        {
                            Adv();
                            field = "?";
                        }
                        return new MemberNode { Obj = left, Field = field };
                    }
                    case T.LBrack:
                    {
                        Adv();
                        var index = ParseExpr(0);
                        Eat(T.RBrack);
                        return new IndexNode { Obj = left, Index = index };
                    }
                    default:
                        return left;
                }
            }

            /// <summary>Parse <c>TypeName(arg1, arg2, ...)</c>.</summary>
            private AstNode ParseComp()
            {
                var name = (string)Cur().V;
                Adv();
                Eat(T.LParen);
                var node = new CompNode { Name = name };
                while (Cur().T != T.RParen && Cur().T != T.EOF)
                {
                    node.Args.Add(ParseExpr(0));
                    if (Cur().T == T.Comma) Adv();
                }
                Eat(T.RParen);
                return node;
            }

            /// <summary>Parse <c>[elem1, elem2, ...]</c>.</summary>
            private AstNode ParseArr()
            {
                Adv();
                var arr = new ArrNode();
                while (Cur().T != T.RBrack && Cur().T != T.EOF)
                {
                    arr.Els.Add(ParseExpr(0));
                    if (Cur().T == T.Comma) Adv();
                }
                Eat(T.RBrack);
                return arr;
            }

            /// <summary>Parse <c>{ key: value, ... }</c>.</summary>
            private AstNode ParseObj()
            {
                Adv();
                var obj = new ObjNode();
                while (Cur().T != T.RBrace && Cur().T != T.EOF)
                {
                    var kt = Cur();
                    string key;
                    if (kt.T == T.Ident || kt.T == T.Str || kt.T == T.Type || kt.T == T.Num)
                    {
                        Adv();
                        key = TokenText(kt);
                    }
                    else if (kt.T == T.StateVar)
                    {
                        Adv();
                        key = ((string)kt.V).Substring(1);
                    }
                    else
                    {
                        Adv();
                        key = "?";
                    }
                    Eat(T.Colon);
                    obj.Entries.Add(new KeyValuePair<string, AstNode>(key, ParseExpr(0)));
                    if (Cur().T == T.Comma) Adv();
                }
                Eat(T.RBrace);
                return obj;
            }
        }
    }
}
