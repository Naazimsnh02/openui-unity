using System;
using System.Collections.Generic;
using System.Text;
using OpenUI.Lang;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    /// <summary>
    /// A view session whose trees come from a test function instead of the parser (chunk coalescing,
    /// pacing, parse exceptions). State, form fields, validation and actions still go through a real
    /// <see cref="OpenUISession"/> (<see cref="Session"/>), so there is one implementation of them.
    /// </summary>
    internal sealed class FakeViewSession : IViewSession, IFormHost
    {
        private readonly Func<string, bool, ElementNode> _parse;
        private readonly OpenUISessionAdapter _inner = OpenUISessionAdapter.Detached();
        private readonly StringBuilder _text = new StringBuilder();

        public FakeViewSession(Func<string, bool, ElementNode> parse)
        {
            _parse = parse;
            _inner.Changed += change =>
            {
                if (change != SessionChange.Tree) Changed?.Invoke(change);
            };
            _inner.ActionTriggered += e => ActionTriggered?.Invoke(e);
            _inner.ErrorsChanged += e => ErrorsChanged?.Invoke(e);
        }

        public OpenUISession Session => _inner.Session;
        public ElementNode Root { get; private set; }
        public bool IsStreaming { get; private set; }
        public bool IsQueryLoading => _inner.IsQueryLoading;
        public IReadOnlyList<OpenUIError> Errors => _inner.Errors;

        /// <summary>Number of <see cref="Append"/> calls; the view coalesces chunks per frame.</summary>
        public int AppendCount { get; private set; }

        public string Text => _text.ToString();

        public event Action<SessionChange> Changed;
        public event Action<ActionEvent> ActionTriggered;
        public event Action<IReadOnlyList<OpenUIError>> ErrorsChanged;

        public void Append(string chunk)
        {
            AppendCount++;
            _text.Append(chunk);
            IsStreaming = true;
            Reparse();
        }

        public void SetResponse(string fullText, bool isStreaming)
        {
            _text.Clear().Append(fullText);
            IsStreaming = isStreaming;
            Reparse();
        }

        public void Complete()
        {
            IsStreaming = false;
            Reparse();
        }

        public void Reset()
        {
            _text.Clear();
            AppendCount = 0;
            Root = null;
            IsStreaming = false;
            _inner.Reset();
            Changed?.Invoke(SessionChange.Tree);
        }

        private void Reparse()
        {
            Root = _parse(_text.ToString(), IsStreaming);
            Changed?.Invoke(SessionChange.Tree);
        }

        public StateField Field(string name, object valueProp, string componentType, string formName) =>
            _inner.Field(name, valueProp, componentType, formName);

        public void Trigger(string label, string formName, ActionPlan action) => _inner.Trigger(label, formName, action);

        public FieldValidator Validator(string formName) => _inner.Validator(formName);

        public bool ValidateBeforeAction(string formName, ActionPlan action, string variant) =>
            _inner.ValidateBeforeAction(formName, action, variant);

        public void ApplyDefault(DefaultValueRequest request) => _inner.ApplyDefault(request);

        public OuiObject FormState(string formName) => _inner.FormState(formName);

        public void Dispose()
        {
            _inner.Dispose();
            Changed = null;
            ActionTriggered = null;
            ErrorsChanged = null;
        }
    }
}
