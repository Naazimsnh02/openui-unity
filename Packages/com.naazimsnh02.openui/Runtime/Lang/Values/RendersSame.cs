// Port of lang-core/src/runtime/renders-same.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>
    /// True when two evaluated values render the same: equal plain data, with elements compared on
    /// what a renderer reads (TypeName, StatementId, ComponentId, Props). <see cref="ElementNode.Partial"/>
    /// is skipped: the parser sets it on every element of a pass, so it flips for finished elements
    /// while later ones stream. The renderer skips a component's Update when this returns true.
    /// </summary>
    public static class RendersSame
    {
        /// <summary>Deeper than any program builds (e.g. a cyclic value): treat as changed.</summary>
        private const int MaxDepth = 64;

        public static bool Check(object a, object b) => Check(a, b, 0);

        private static bool Check(object a, object b, int depth)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;

            // Primitives: Object.is semantics (NaN equals NaN, +0 differs from -0).
            bool na = IsNumber(a), nb = IsNumber(b);
            if (na || nb) return na && nb && SameNumber(Convert.ToDouble(a), Convert.ToDouble(b));
            if (a is string sa) return b is string sb && string.Equals(sa, sb, StringComparison.Ordinal);
            if (a is bool ba) return b is bool bb && ba == bb;
            if (b is string || b is bool) return false;

            if (depth > MaxDepth) return false;

            if (a is OuiList la)
            {
                if (!(b is OuiList lb) || la.Count != lb.Count) return false;
                for (int i = 0; i < la.Count; i++)
                    if (!Check(la[i], lb[i], depth + 1)) return false;
                return true;
            }
            if (b is OuiList) return false;

            if (a is ElementNode || b is ElementNode)
            {
                if (!(a is ElementNode x) || !(b is ElementNode y)) return false;
                return string.Equals(x.TypeName, y.TypeName, StringComparison.Ordinal)
                    && string.Equals(x.StatementId, y.StatementId, StringComparison.Ordinal)
                    && string.Equals(x.ComponentId, y.ComponentId, StringComparison.Ordinal)
                    && Check(x.Props, y.Props, depth + 1);
            }

            if (a is OuiObject oa) return b is OuiObject ob && SameObject(oa, ob, depth);

            // Plain-object shapes in JS, so compared structurally here.
            if (a is ActionPlan pa) return b is ActionPlan pb && SamePlan(pa, pb, depth);
            if (a is StateBinding sba) return b is StateBinding sbb && string.Equals(sba.Name, sbb.Name, StringComparison.Ordinal);

            // Other class instances compare by identity (already checked above).
            return false;
        }

        /// <summary>The value model uses double; other numeric types (hand-built trees) are accepted too.</summary>
        private static bool IsNumber(object v) =>
            v is double || v is int || v is long || v is float || v is decimal || v is short || v is byte || v is uint || v is ulong;

        private static bool SameNumber(double a, double b)
        {
            if (double.IsNaN(a)) return double.IsNaN(b);
            if (a == 0 && b == 0) return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
            return a == b;
        }

        /// <summary>Same keys in the same order: components may iterate an object's keys.</summary>
        private static bool SameObject(OuiObject a, OuiObject b, int depth)
        {
            if (a.Count != b.Count) return false;
            var ka = a.Keys;
            var kb = b.Keys;
            for (int i = 0; i < ka.Count; i++)
            {
                if (!string.Equals(ka[i], kb[i], StringComparison.Ordinal)) return false;
                if (!Check(a[ka[i]], b[kb[i]], depth + 1)) return false;
            }
            return true;
        }

        private static bool SamePlan(ActionPlan a, ActionPlan b, int depth)
        {
            var sa = a.Steps;
            var sb = b.Steps;
            if (sa == null || sb == null) return sa == sb;
            if (sa.Count != sb.Count) return false;
            for (int i = 0; i < sa.Count; i++)
                if (!SameStep(sa[i], sb[i], depth + 1)) return false;
            return true;
        }

        private static bool SameStep(ActionStep a, ActionStep b, int depth)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            return string.Equals(a.Type, b.Type, StringComparison.Ordinal)
                && string.Equals(a.StatementId, b.StatementId, StringComparison.Ordinal)
                && a.RefType == b.RefType
                && string.Equals(a.Message, b.Message, StringComparison.Ordinal)
                && a.HasContext == b.HasContext
                && Check(a.Context, b.Context, depth + 1)
                && string.Equals(a.Url, b.Url, StringComparison.Ordinal)
                && string.Equals(a.Target, b.Target, StringComparison.Ordinal)
                // AST nodes are immutable and cached per completed statement: identity is enough.
                && ReferenceEquals(a.ValueAst, b.ValueAst)
                && SameStrings(a.Targets, b.Targets)
                && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
                && Check(a.Params, b.Params, depth + 1);
        }

        private static bool SameStrings(List<string> a, List<string> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }
    }
}
