using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    /// <summary>
    /// A stream of text chunks: a live model response, a recorded replay or a test mock.
    /// The renderer cannot tell them apart.
    /// </summary>
    public interface IChunkSource
    {
        /// <summary>Returns the next chunk, or null when the stream has ended.</summary>
        Task<string> NextAsync(CancellationToken ct);
    }
}
