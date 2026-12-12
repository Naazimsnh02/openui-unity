using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    /// <summary>Host tools that <c>Query()</c> and <c>Mutation()</c> statements call.</summary>
    public interface IToolProvider
    {
        Task<object> CallAsync(string tool, OuiObject args, CancellationToken ct);
    }
}
