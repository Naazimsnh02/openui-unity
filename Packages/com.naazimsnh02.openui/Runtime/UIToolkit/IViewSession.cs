using System;
using System.Collections.Generic;
using OpenUI.Lang;

namespace OpenUI.UIToolkit
{
    /// <summary>What changed in a session, so the view knows how much to redo.</summary>
    public enum SessionChange
    {
        /// <summary>A new tree was parsed. Unchanged elements skip Update (RendersSame).</summary>
        Tree,

        /// <summary>State, form or validation values changed. Every mounted component is updated.</summary>
        State,

        /// <summary>Query or mutation results or loading status changed. Every mounted component is updated.</summary>
        Query,
    }

    /// <summary>
    /// What components reach through <see cref="RenderContext"/>: state fields, actions and query
    /// status. Implemented by every <see cref="IViewSession"/>.
    /// </summary>
    public interface IRenderHost
    {
        bool IsQueryLoading { get; }

        /// <summary>A readable, writable value: a bound <c>$var</c>, a form field, or page-level state.</summary>
        StateField Field(string name, object valueProp, string componentType, string formName);

        /// <summary>Runs an action plan; a null plan sends the label to the assistant.</summary>
        void Trigger(string label, string formName, ActionPlan action);
    }

    /// <summary>
    /// Host surface for form components, implemented by <see cref="OpenUISessionAdapter"/> and
    /// reached through <see cref="RenderContext.Forms"/>: validation per form, the submit rule of a
    /// primary button, persisted component defaults and the raw form state. The session is the one
    /// source of truth for all of it.
    /// </summary>
    public interface IFormHost
    {
        /// <summary>The validator of a form (null: page level); fields register their rules with it.</summary>
        FieldValidator Validator(string formName);

        /// <summary>False when a primary button inside <paramref name="formName"/> must not fire (its form fails validation).</summary>
        bool ValidateBeforeAction(string formName, ActionPlan action, string variant);

        /// <summary>Persists a component's default value once streaming ends, unless the field has one.</summary>
        void ApplyDefault(DefaultValueRequest request);

        /// <summary>The form state an action event would carry.</summary>
        OuiObject FormState(string formName);
    }

    /// <summary>
    /// The seam between <see cref="OpenUIView"/> and the language runtime. The view buffers chunks,
    /// calls <see cref="Append"/> once per frame, and draws <see cref="Root"/> after
    /// <see cref="Changed"/>. <see cref="OpenUISessionAdapter"/> plugs in <see cref="OpenUISession"/>
    /// (<see cref="OpenUISessionAdapter.Detached"/> for hand-built trees).
    /// </summary>
    public interface IViewSession : IRenderHost, IDisposable
    {
        /// <summary>Evaluated tree to draw; null when nothing renders.</summary>
        ElementNode Root { get; }

        bool IsStreaming { get; }

        IReadOnlyList<OpenUIError> Errors { get; }

        event Action<SessionChange> Changed;
        event Action<ActionEvent> ActionTriggered;
        event Action<IReadOnlyList<OpenUIError>> ErrorsChanged;

        void Append(string chunk);
        void SetResponse(string fullText, bool isStreaming);

        /// <summary>The stream ended: finalize the tail, then run queries.</summary>
        void Complete();

        /// <summary>Forget the answer and its state.</summary>
        void Reset();
    }
}
