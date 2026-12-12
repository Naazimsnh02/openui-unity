// Port of lang-core/src/parser/tokens.ts @ d347e54
namespace OpenUI.Lang
{
    /// <summary>Token type discriminant.</summary>
    public enum T
    {
        Newline = 0,
        LParen = 1,
        RParen = 2,
        LBrack = 3,
        RBrack = 4,
        LBrace = 5,
        RBrace = 6,
        Comma = 7,
        Colon = 8,
        Equals = 9,
        True = 10,
        False = 11,
        Null = 12,
        EOF = 13,
        /// <summary>Carries a string value.</summary>
        Str = 14,
        /// <summary>Carries a numeric value.</summary>
        Num = 15,
        /// <summary>Lowercase identifier: becomes a reference.</summary>
        Ident = 16,
        /// <summary>PascalCase identifier: becomes a component name or reference.</summary>
        Type = 17,
        /// <summary>$identifier: reactive state reference.</summary>
        StateVar = 18,
        Dot = 19,
        Plus = 20,
        Minus = 21,
        Star = 22,
        Slash = 23,
        Percent = 24,
        EqEq = 25,
        NotEq = 26,
        Greater = 27,
        Less = 28,
        GreaterEq = 29,
        LessEq = 30,
        And = 31,
        Or = 32,
        Not = 33,
        Question = 34,
        /// <summary>@identifier: built-in function call.</summary>
        BuiltinCall = 35,
    }

    public sealed class Token
    {
        public T T;
        /// <summary>A string (Str, Ident, Type, StateVar, BuiltinCall) or a double (Num); else null.</summary>
        public object V;
        /// <summary>Source offset, or -1. Set on the tokens that can open or close a statement: identifiers, newlines, EOF.</summary>
        public int Start = -1;

        public Token(T t)
        {
            T = t;
        }

        public Token(T t, object v, int start = -1)
        {
            T = t;
            V = v;
            Start = start;
        }

        public static readonly Token Eof = new Token(T.EOF);
    }
}
