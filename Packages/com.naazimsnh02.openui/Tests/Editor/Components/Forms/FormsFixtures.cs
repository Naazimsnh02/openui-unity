using System.Collections.Generic;
using OpenUI.Components;
using OpenUI.Components.Forms;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Forms
{
    internal static class F
    {
        /// <summary>The real standard registry: forms are tested with the real Stack, Buttons and Button.</summary>
        public static ComponentRegistry Registry() => StandardLibrary.CreateRegistry();

        public static OpenUIView View() => new OpenUIView { Components = Registry(), ShowDiagnostics = false, AnimateEntries = false };

        public static ElementNode S(string id, string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, StatementId = id, ComponentId = id, Props = Obj(props) };

        public static ElementNode I(string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, Props = Obj(props) };

        public static OuiObject Obj(params (string, object)[] props)
        {
            var o = new OuiObject();
            foreach (var (k, v) in props) o[k] = v;
            return o;
        }

        public static OuiList List(params object[] items) => new OuiList(items);

        public static ElementNode Stack(string id, params object[] children) => S(id, "Stack", ("children", new OuiList(children)));

        public static ElementNode Submit(string id = "submit", string label = "Send", string variant = "primary") =>
            S(id, "Button", ("label", label), ("action", ToAssistant(label)), ("variant", variant));

        public static ActionPlan ToAssistant(string message) => new ActionPlan
        {
            Steps = new List<ActionStep> { new ActionStep { Type = ActionStepTypes.ContinueConversation, Message = message } },
        };

        public static ElementNode Form(string id, string name, object fields, params ElementNode[] buttons) =>
            S(id, "Form", ("name", name), ("buttons", I("Buttons", ("buttons", new OuiList(buttons)))), ("fields", fields));

        public static ElementNode Control(string id, string label, ElementNode input, string hint = null) =>
            S(id, "FormControl", ("label", label), ("input", input), ("hint", hint));

        public static T Find<T>(OpenUIView view, string id) where T : OpenUIComponent => (T)view.Tree.Find(id);

        /// <summary>A field's value as the session stores it (unwrapped).</summary>
        public static object FieldValue(OpenUIView view, string form, string field) => view.Session.GetFieldValue(form, field);

        /// <summary>A field's raw <c>{ value, componentType }</c> entry in the session's store, or null.</summary>
        public static OuiObject FormEntry(OpenUIView view, string form, string field) =>
            (string.IsNullOrEmpty(form) ? view.Session.Store.Get(field) : (view.Session.Store.Get(form) as OuiObject)?[field]) as OuiObject;

        public static EditorWindow Attach(OpenUIView view)
        {
            var window = ScriptableObject.CreateInstance<EditorWindow>();
            window.Show();
            window.rootVisualElement.Add(view);
            return window;
        }
    }
}
