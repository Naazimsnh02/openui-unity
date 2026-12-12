using System;
using System.Collections.Generic;
using OpenUI.Lang;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Plugs the headless <see cref="OpenUISession"/> into <see cref="OpenUIView"/>: a thin
    /// pass-through. The session owns state, form fields (<c>{ value, componentType }</c> per form),
    /// validation, queries and actions; this class only translates its change kinds.
    /// </summary>
    public sealed class OpenUISessionAdapter : IViewSession, IFormHost
    {
        private ElementNode _announcedRoot;
        private bool _announcedStreaming;

        public OpenUISessionAdapter(OpenUISession session)
        {
            Session = session ?? throw new ArgumentNullException(nameof(session));
            Session.Changed += OnChanged;
            Session.ActionTriggered += OnAction;
            Session.ErrorsChanged += OnErrors;
        }

        public OpenUISession Session { get; }

        private static Library _empty;

        /// <summary>A library with no components: the runtime behind hand-built trees (<see cref="OpenUIView.RenderTree"/>).</summary>
        public static Library EmptyLibrary => _empty ??= Library.FromSpecJson("{\"schema\":{}}");

        /// <summary>
        /// A session with no program, for hosts that draw hand-built trees: state, form fields,
        /// validation and actions still go through <see cref="OpenUISession"/>.
        /// </summary>
        public static OpenUISessionAdapter Detached(SessionOptions options = null) =>
            new OpenUISessionAdapter(new OpenUISession(EmptyLibrary, options));
        public ElementNode Root => Session.Root;
        public bool IsStreaming => Session.IsStreaming;
        public bool IsQueryLoading => Session.IsQueryLoading;
        public IReadOnlyList<OpenUIError> Errors => Session.Errors;

        public event Action<SessionChange> Changed;
        public event Action<ActionEvent> ActionTriggered;
        public event Action<IReadOnlyList<OpenUIError>> ErrorsChanged;

        public void Append(string chunk) => Session.Append(chunk);
        public void SetResponse(string fullText, bool isStreaming) => Session.SetResponse(fullText, isStreaming);
        public void Complete() => Session.Complete();
        public void Reset() => Session.Reset();

        public StateField Field(string name, object valueProp, string componentType, string formName) =>
            Session.Field(name, valueProp, componentType, formName);

        /// <summary>Runs the plan. Tool and mutation failures become session errors; the task never faults.</summary>
        public void Trigger(string label, string formName, ActionPlan action) =>
            _ = Session.TriggerAction(label, formName, action);

        public FieldValidator Validator(string formName) => Session.GetFormValidator(formName);

        public bool ValidateBeforeAction(string formName, ActionPlan action, string variant) =>
            Session.ValidateBeforeAction(formName, action, variant);

        public void ApplyDefault(DefaultValueRequest request) => Session.ApplyDefault(request);

        public OuiObject FormState(string formName) => Session.GetFormState(formName);

        private void OnChanged(SessionChangeKind kind)
        {
            // Every re-evaluation gives a new root (the view re-reads Root on every change); a Tree
            // change lets RendersSame skip unchanged elements, State and Query force an update.
            if ((kind & SessionChangeKind.Tree) != 0 || !ReferenceEquals(_announcedRoot, Session.Root) ||
                _announcedStreaming != Session.IsStreaming)
            {
                _announcedRoot = Session.Root;
                _announcedStreaming = Session.IsStreaming;
                Changed?.Invoke(SessionChange.Tree);
            }
            if ((kind & SessionChangeKind.State) != 0) Changed?.Invoke(SessionChange.State);
            if ((kind & SessionChangeKind.Query) != 0) Changed?.Invoke(SessionChange.Query);
        }

        private void OnAction(ActionEvent e) => ActionTriggered?.Invoke(e);
        private void OnErrors(IReadOnlyList<OpenUIError> errors) => ErrorsChanged?.Invoke(errors);

        public void Dispose()
        {
            Session.Changed -= OnChanged;
            Session.ActionTriggered -= OnAction;
            Session.ErrorsChanged -= OnErrors;
            Session.Dispose();
            Changed = null;
            ActionTriggered = null;
            ErrorsChanged = null;
        }
    }
}
