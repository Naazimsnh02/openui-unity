using System;
using System.Collections.Generic;
using System.Reflection;

namespace OpenUI.UIToolkit
{
    /// <summary>Maps component names to factories for their renderers.</summary>
    public sealed class ComponentRegistry
    {
        private readonly Dictionary<string, Func<OpenUIComponent>> _factories =
            new Dictionary<string, Func<OpenUIComponent>>(StringComparer.Ordinal);

        public IEnumerable<string> Names => _factories.Keys;

        public ComponentRegistry Register(string name, Func<OpenUIComponent> factory)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("Component name is required.", nameof(name));
            _factories[name] = factory ?? throw new ArgumentNullException(nameof(factory));
            return this;
        }

        /// <summary>Registers a component under the name in its <see cref="OpenUIComponentAttribute"/>.</summary>
        public ComponentRegistry Register<T>() where T : OpenUIComponent, new()
        {
            var attribute = typeof(T).GetCustomAttribute<OpenUIComponentAttribute>(false);
            if (attribute == null || string.IsNullOrEmpty(attribute.Name))
                throw new InvalidOperationException($"{typeof(T).Name} needs [OpenUIComponent(name)], or use Register(name, factory).");
            return Register(attribute.Name, () => new T());
        }

        public bool Contains(string name) => name != null && _factories.ContainsKey(name);

        public OpenUIComponent Create(string name) =>
            name != null && _factories.TryGetValue(name, out var f) ? f() : null;
    }
}
