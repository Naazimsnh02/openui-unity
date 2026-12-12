using System;
using OpenUI.Lang;
using UnityEngine;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Runs a component's Create, Update or Dispose so a throw never reaches the host: the error
    /// is returned as an <see cref="OpenUIError"/> with code <c>render-error</c>, and the caller
    /// keeps the last good element (port of react-lang's ElementErrorBoundary).
    /// </summary>
    public static class ErrorBoundary
    {
        public const string RenderErrorCode = "render-error";

        /// <summary>Log caught exceptions as warnings with their stack trace. On by default.</summary>
        public static bool LogExceptions { get; set; } = true;

        /// <summary>Runs <paramref name="body"/>; returns null on success or the error on a throw.</summary>
        public static OpenUIError Run(ElementNode node, string phase, Action body)
        {
            try
            {
                body();
                return null;
            }
            catch (Exception e)
            {
                var name = node?.TypeName ?? "Unknown";
                if (LogExceptions) Debug.LogWarning($"[OpenUI] {name}.{phase} threw: {e}");
                return new OpenUIError
                {
                    Source = OpenUIErrorSources.Runtime,
                    Code = RenderErrorCode,
                    Component = name,
                    StatementId = node?.StatementId,
                    Message = $"Component {name} render failed: {e.Message}",
                };
            }
        }
    }
}
