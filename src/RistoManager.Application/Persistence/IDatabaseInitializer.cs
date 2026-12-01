using System.Threading;
using System.Threading.Tasks;

namespace RistoManager.Application.Persistence;

/// <summary>
/// Prepares the local persistence store before the application starts using it.
/// </summary>
public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
