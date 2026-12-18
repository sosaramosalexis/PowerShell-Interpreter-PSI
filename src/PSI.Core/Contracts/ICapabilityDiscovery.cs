using PSI.Core.Models;

namespace PSI.Core.Contracts;

public interface ICapabilityDiscovery
{
    Task<CapabilityCatalog> DiscoverAsync(CancellationToken cancellationToken = default);
}
