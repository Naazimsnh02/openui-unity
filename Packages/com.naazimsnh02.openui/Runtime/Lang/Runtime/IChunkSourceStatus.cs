namespace OpenUI.Lang
{
    /// <summary>
    /// Optional status of an <see cref="IChunkSource"/> (implemented by live model streams), read by
    /// the renderer after the stream ends or fails.
    /// </summary>
    public interface IChunkSourceStatus
    {
        /// <summary>The model declined the request; the partial answer should be discarded.</summary>
        bool IsRefusal { get; }

        /// <summary>Provider stop reason, e.g. "end_turn", "max_tokens" (answer truncated); null if unknown.</summary>
        string StopReason { get; }
    }
}
