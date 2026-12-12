using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>Helpers for the layout, content, buttons and markdown component tests.</summary>
    internal static class D1
    {
        public static OpenUIView View()
        {
            var view = new OpenUIView
            {
                Components = StandardLibrary.CreateRegistry(),
                ShowDiagnostics = false,
                AnimateEntries = false,
            };
            return view;
        }

        /// <summary>An element from a named statement (stable identity across renders).</summary>
        public static ElementNode S(string id, string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, StatementId = id, ComponentId = id, Props = Obj(props) };

        /// <summary>An inline element.</summary>
        public static ElementNode I(string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, Props = Obj(props) };

        public static OuiObject Obj(params (string, object)[] props)
        {
            var o = new OuiObject();
            foreach (var (k, v) in props) o[k] = v;
            return o;
        }

        public static OuiList L(params object[] items) => new OuiList(items);

        public static ElementNode Text(string id, string text) => S(id, "TextContent", ("text", text));

        public static ActionPlan ToAssistant(string message) => new ActionPlan
        {
            Steps = { new ActionStep { Type = ActionStepTypes.ContinueConversation, Message = message } },
        };

        public static T Find<T>(OpenUIView view, string id) where T : OpenUIComponent
        {
            var c = view.Tree.Find(id);
            Assert.That(c, Is.Not.Null, "no component for statement " + id);
            Assert.That(c, Is.InstanceOf<T>());
            return (T)c;
        }

        public static List<ActionEvent> Capture(OpenUIView view)
        {
            var events = new List<ActionEvent>();
            view.ActionTriggered += e => events.Add(e);
            return events;
        }

        public static void AssertNoErrors(OpenUIView view)
        {
            var errors = view.Tree.RenderErrors;
            Assert.That(errors.Count, Is.EqualTo(0), errors.Count > 0 ? errors[0].Component + ": " + errors[0].Message : "");
        }

        /// <summary>Sets a <c>$variable</c> in the view's session (as the host would) and renders the change.</summary>
        public static void SetBinding(OpenUIView view, string name, object value)
        {
            if (view.ViewSession == null) view.RenderTree(null, false);
            view.Session.Store.Set(name, value);
            view.Flush();
        }

        public static object Binding(OpenUIView view, string name) => view.Session.Store.Get(name);

        public static int CountClass(VisualElement root, string className) =>
            root.Query(className: className).ToList().Count;
    }
}
