using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using OpenUI.Lang;
using UnityEngine.Scripting;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Builds a component's JSON Schema (and so its prompt signature) from a
    /// <see cref="TypedComponent{TArgs}"/>: <see cref="OpenUIComponentAttribute"/> gives the name and
    /// description, the <see cref="PropAttribute"/> members of the args class give the props in index order.
    /// The schema has the shape zod writes, so validation, the prompt and the renderer agree.
    /// <list type="table">
    /// <item><c>string</c> → <c>string</c>; <c>double</c>, <c>float</c>, <c>int</c>, <c>long</c> (nullable or not) → <c>number</c>; <c>bool</c> → <c>boolean</c></item>
    /// <item>an enum → a kebab-case string enum (<c>ExtraLarge</c> → <c>"extra-large"</c>)</item>
    /// <item><c>List&lt;T&gt;</c>, <c>T[]</c>, <c>IReadOnlyList&lt;T&gt;</c> → <c>T[]</c></item>
    /// <item><see cref="ActionPlan"/> → <c>ActionExpression</c></item>
    /// <item><see cref="ElementNode"/> → a child slot: <see cref="PropAttribute.Components"/>, or <c>any</c></item>
    /// <item><see cref="StateBinding"/> → <c>$binding&lt;T&gt;</c> (<see cref="PropAttribute.BindingType"/>)</item>
    /// <item><see cref="OuiObject"/> → <c>Record&lt;string, any&gt;</c>; <see cref="OuiList"/> → <c>any[]</c>; <c>object</c> → <c>any</c></item>
    /// </list>
    /// </summary>
    [Preserve]
    public static class TypedSchema
    {
        /// <summary>The library definition of component type <typeparamref name="T"/>, with a <c>new T()</c> renderer.</summary>
        public static ComponentDefinition Describe<T>() where T : OpenUIComponent, new() =>
            Describe(typeof(T), (Func<OpenUIComponent>)(() => new T()));

        /// <summary>The library definition of a <see cref="TypedComponent{TArgs}"/> type.</summary>
        public static ComponentDefinition Describe(Type componentType, Func<OpenUIComponent> factory = null)
        {
            var attribute = componentType.GetCustomAttribute<OpenUIComponentAttribute>(false);
            if (attribute == null || string.IsNullOrEmpty(attribute.Name))
                throw new InvalidOperationException(componentType.Name + " needs [OpenUIComponent(name, description)].");
            var argsType = ArgsTypeOf(componentType) ?? throw new InvalidOperationException(
                componentType.Name + " is not a TypedComponent<TArgs>: describe its props with Extend().Add(name, schemaJson, factory).");

            var bindable = new List<string>();
            var schema = ForArgs(argsType, bindable);
            return new ComponentDefinition
            {
                Name = attribute.Name,
                Description = attribute.Description,
                Props = schema,
                Bindable = bindable,
                Renderer = factory,
            };
        }

        /// <summary>The <c>TArgs</c> of a <see cref="TypedComponent{TArgs}"/> subclass, or null.</summary>
        public static Type ArgsTypeOf(Type componentType)
        {
            for (var t = componentType; t != null; t = t.BaseType)
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(TypedComponent<>))
                    return t.GetGenericArguments()[0];
            return null;
        }

        /// <summary>The props object schema of an args class; bindable prop names are added to <paramref name="bindable"/>.</summary>
        public static OuiObject ForArgs(Type argsType, ICollection<string> bindable = null)
        {
            var properties = new OuiObject();
            var required = new OuiList();
            foreach (var prop in PropMapper.Describe(argsType))
            {
                var node = ForType(prop.Type, prop.Attribute, out bool isBinding);
                if (!string.IsNullOrEmpty(prop.Description)) node["description"] = prop.Description;
                properties[prop.Name] = node;
                if (prop.Required) required.Add(prop.Name);
                if (isBinding) bindable?.Add(prop.Name);
            }
            var schema = new OuiObject { ["type"] = "object", ["properties"] = properties };
            if (required.Count > 0) schema["required"] = required;
            schema["additionalProperties"] = false;
            return schema;
        }

        private static OuiObject ForType(Type type, PropAttribute attribute, out bool isBinding)
        {
            isBinding = false;
            if (type == typeof(StateBinding))
            {
                isBinding = true;
                return ForType(attribute?.BindingType ?? typeof(string), null, out _);
            }
            var underlying = Nullable.GetUnderlyingType(type) ?? type;
            if (underlying == typeof(string)) return new OuiObject { ["type"] = "string" };
            if (underlying == typeof(double) || underlying == typeof(float) || underlying == typeof(int) ||
                underlying == typeof(long) || underlying == typeof(decimal))
                return new OuiObject { ["type"] = "number" };
            if (underlying == typeof(bool)) return new OuiObject { ["type"] = "boolean" };
            if (underlying.IsEnum)
                return new OuiObject
                {
                    ["type"] = "string",
                    ["enum"] = new OuiList(Enum.GetNames(underlying).Select(n => (object)PascalToKebab(n))),
                };
            if (type == typeof(ActionPlan)) return new OuiObject { ["$ref"] = "#/$defs/ActionExpression" };
            if (type == typeof(ElementNode)) return ComponentSlot(attribute);
            if (type == typeof(OuiObject))
                return new OuiObject
                {
                    ["type"] = "object",
                    ["propertyNames"] = new OuiObject { ["type"] = "string" },
                    ["additionalProperties"] = new OuiObject(),
                };
            if (type == typeof(OuiList)) return new OuiObject { ["type"] = "array", ["items"] = new OuiObject() };

            var element = ElementType(type);
            if (element != null)
            {
                var items = element == typeof(ElementNode) ? ComponentSlot(attribute) : ForType(element, null, out _);
                return new OuiObject { ["type"] = "array", ["items"] = items };
            }
            return new OuiObject(); // object and anything else: any
        }

        private static OuiObject ComponentSlot(PropAttribute attribute)
        {
            var names = attribute?.Components;
            if (names == null || names.Length == 0) return new OuiObject();
            var refs = new OuiList(names.Select(n => (object)new OuiObject { ["$ref"] = "#/$defs/" + n }));
            return new OuiObject { ["anyOf"] = refs };
        }

        private static Type ElementType(Type type)
        {
            if (type.IsArray) return type.GetElementType();
            if (type.IsGenericType)
            {
                var def = type.GetGenericTypeDefinition();
                if (def == typeof(List<>) || def == typeof(IReadOnlyList<>) || def == typeof(IList<>) ||
                    def == typeof(IEnumerable<>) || def == typeof(IReadOnlyCollection<>))
                    return type.GetGenericArguments()[0];
            }
            return null;
        }

        /// <summary><c>ExtraLarge</c> → <c>extra-large</c>; the inverse of <see cref="Props.KebabToPascal"/>.</summary>
        public static string PascalToKebab(string name)
        {
            var sb = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c))
                {
                    if (i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]) ||
                                  (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsUpper(name[i - 1]))))
                        sb.Append('-');
                    sb.Append(char.ToLowerInvariant(c));
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }

    /// <summary>Unity-side verbs for <see cref="LibraryBuilder"/>: typed components and renderer factories.</summary>
    [Preserve]
    public static class LibraryBuilderExtensions
    {
        /// <summary>
        /// Adds a <see cref="TypedComponent{TArgs}"/>: its schema and signature come from the attributes.
        /// <paramref name="slot"/> (<c>"Card"</c> or <c>"Parent.prop"</c>) also adds it to that union.
        /// </summary>
        public static LibraryBuilder Add<T>(this LibraryBuilder builder, string slot = null) where T : OpenUIComponent, new() =>
            builder.Add(TypedSchema.Describe<T>(), slot == null ? null : new[] { slot });

        public static LibraryBuilder Add<T>(this LibraryBuilder builder, string[] slots) where T : OpenUIComponent, new() =>
            builder.Add(TypedSchema.Describe<T>(), slots);

        /// <summary>Replaces a component with a typed one of the same name.</summary>
        public static LibraryBuilder Override<T>(this LibraryBuilder builder) where T : OpenUIComponent, new() =>
            builder.Override(TypedSchema.Describe<T>());

        /// <summary>The reflection-free path: a props schema in JSON plus a factory (IL2CPP-proof).</summary>
        public static LibraryBuilder Add(this LibraryBuilder builder, string name, string schemaJson, Func<OpenUIComponent> factory,
            string description = null, string[] slots = null, IEnumerable<string> bindable = null) =>
            builder.Add(ComponentDefinition.FromJson(name, schemaJson, description, factory, bindable), slots);

        /// <summary>Registers every renderer the library carries (components added with a factory or as a type).</summary>
        public static ComponentRegistry RegisterLibrary(this ComponentRegistry registry, Library library)
        {
            if (library == null) return registry;
            foreach (var kv in library.Renderers)
                if (kv.Value is Func<OpenUIComponent> factory) registry.Register(kv.Key, factory);
            return registry;
        }
    }
}
