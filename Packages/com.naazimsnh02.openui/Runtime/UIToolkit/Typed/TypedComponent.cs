using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// A component whose props arrive as a typed args object instead of <see cref="Props"/>.
    /// Members of <typeparamref name="TArgs"/> marked with <see cref="PropAttribute"/> are filled
    /// by name on every update: <c>string</c>, numbers (nullable or not), <c>bool</c>, enums
    /// (kebab-case values), <see cref="ActionPlan"/>, <see cref="ElementNode"/>, element lists,
    /// <see cref="OuiList"/>, <see cref="OuiObject"/>, <see cref="StateBinding"/>, <c>object</c>,
    /// and lists or arrays of strings and numbers.
    /// </summary>
    public abstract class TypedComponent<TArgs> : OpenUIComponent where TArgs : class, new()
    {
        /// <summary>The props of the latest update, for anything the args class does not cover.</summary>
        protected Props RawProps { get; private set; }

        protected sealed override void Update(Props props, RenderContext ctx)
        {
            RawProps = props;
            Update(PropMapper<TArgs>.Map(props), ctx);
        }

        protected abstract void Update(TArgs args, RenderContext ctx);
    }

    /// <summary>One <c>[Prop]</c> member of an args class, in positional order.</summary>
    public sealed class PropInfo
    {
        internal PropInfo(MemberInfo member, PropAttribute attribute, Type type)
        {
            Member = member;
            Attribute = attribute;
            Type = type;
        }

        public string Name => Attribute.Name ?? Member.Name;
        public int Index => Attribute.Index;
        public bool Required => Attribute.Required;
        public string Description => Attribute.Description;
        public Type Type { get; }
        public MemberInfo Member { get; }
        public PropAttribute Attribute { get; }

        internal void Set(object target, object value)
        {
            if (Member is FieldInfo f) f.SetValue(target, value);
            else ((PropertyInfo)Member).SetValue(target, value);
        }
    }

    /// <summary>Maps <see cref="Props"/> to an args class by reflection; the member list is cached per type.</summary>
    public static class PropMapper<TArgs> where TArgs : class, new()
    {
        /// <summary>The <c>[Prop]</c> members in positional order (used by schema generation too).</summary>
        public static readonly IReadOnlyList<PropInfo> Members = PropMapper.Describe(typeof(TArgs));

        public static TArgs Map(Props props)
        {
            var args = new TArgs();
            foreach (var m in Members)
            {
                var value = PropMapper.Convert(props, m.Name, m.Type);
                if (value != null) m.Set(args, value);
            }
            return args;
        }
    }

    /// <summary>Non-generic helpers for <see cref="PropMapper{TArgs}"/>.</summary>
    public static class PropMapper
    {
        public static IReadOnlyList<PropInfo> Describe(Type argsType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var members = new List<PropInfo>();
            foreach (var f in argsType.GetFields(flags))
            {
                var a = f.GetCustomAttribute<PropAttribute>(true);
                if (a != null) members.Add(new PropInfo(f, a, f.FieldType));
            }
            foreach (var p in argsType.GetProperties(flags))
            {
                var a = p.GetCustomAttribute<PropAttribute>(true);
                if (a != null && p.CanWrite) members.Add(new PropInfo(p, a, p.PropertyType));
            }
            var ordered = members.OrderBy(m => m.Index).ToList();
            for (int i = 1; i < ordered.Count; i++)
                if (ordered[i].Index == ordered[i - 1].Index)
                    throw new InvalidOperationException(
                        $"{argsType.Name}: props '{ordered[i - 1].Name}' and '{ordered[i].Name}' share index {ordered[i].Index}.");
            return ordered;
        }

        /// <summary>Converts prop <paramref name="name"/> to <paramref name="type"/>; null when absent or not convertible.</summary>
        public static object Convert(Props props, string name, Type type)
        {
            var raw = props.Raw(name);
            if (raw == null) return null;
            var underlying = Nullable.GetUnderlyingType(type) ?? type;

            if (underlying == typeof(string)) return props.String(name);
            if (underlying == typeof(double)) return props.Number(name);
            if (underlying == typeof(float)) return (float?)props.Number(name);
            if (underlying == typeof(int)) return ToInt(props.Number(name));
            if (underlying == typeof(long)) return (long?)props.Number(name);
            if (underlying == typeof(bool)) return raw is bool || raw is string ? props.Bool(name) : (object)null;
            if (underlying.IsEnum) return ToEnum(props.String(name), underlying);
            if (type == typeof(object)) return raw;
            if (type.IsInstanceOfType(raw)) return raw; // ActionPlan, ElementNode, OuiList, OuiObject, StateBinding
            if (type == typeof(IReadOnlyList<ElementNode>) || type == typeof(List<ElementNode>) || type == typeof(ElementNode[]))
            {
                var els = props.Elements(name);
                if (type == typeof(ElementNode[])) return els.ToArray();
                return type == typeof(List<ElementNode>) ? els.ToList() : els;
            }
            if (type == typeof(IReadOnlyList<object>) || type == typeof(List<object>))
            {
                var list = props.List(name);
                return type == typeof(List<object>) ? list.ToList() : list;
            }
            if (type == typeof(string[]) || type == typeof(List<string>))
            {
                var strings = props.List(name).Select(ItemToString).ToList();
                return type == typeof(string[]) ? strings.ToArray() : (object)strings;
            }
            if (type == typeof(double[]) || type == typeof(List<double>))
            {
                var numbers = props.List(name).Select(ItemToDouble).ToList();
                return type == typeof(double[]) ? numbers.ToArray() : (object)numbers;
            }
            return null;
        }

        private static object ToInt(double? d)
        {
            if (d == null || double.IsNaN(d.Value)) return null;
            return (int)Math.Round(Math.Max(int.MinValue, Math.Min(int.MaxValue, d.Value)));
        }

        private static object ToEnum(string value, Type enumType)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var pascal = Props.KebabToPascal(value);
            foreach (var n in Enum.GetNames(enumType))
                if (string.Equals(n, pascal, StringComparison.OrdinalIgnoreCase))
                    return Enum.Parse(enumType, n);
            return null;
        }

        private static string ItemToString(object item) =>
            new Props(new OuiObject { ["v"] = item }).String("v");

        private static double ItemToDouble(object item) =>
            new Props(new OuiObject { ["v"] = item }).Number("v") ?? double.NaN;
    }
}
