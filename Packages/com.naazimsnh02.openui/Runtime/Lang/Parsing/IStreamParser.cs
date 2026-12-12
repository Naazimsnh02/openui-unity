namespace OpenUI.Lang
{
    /// <summary>
    /// Incremental parser (language.md section 4). The invariant every implementation keeps:
    /// pushing a program in any chunks and completing gives the same result as a batch parse.
    /// </summary>
    public interface IStreamParser
    {
        /// <summary>Appends a chunk and returns the result so far.</summary>
        ParseResult Push(string chunk, bool complete = false);

        /// <summary>Replaces the whole text; diffs against the previous text and resets if it is not an append.</summary>
        ParseResult Set(string fullText, bool complete = false);

        /// <summary>Returns the current result without new input.</summary>
        ParseResult GetResult(bool complete = false);
    }
}
