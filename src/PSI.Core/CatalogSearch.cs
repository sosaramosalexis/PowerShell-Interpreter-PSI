using PSI.Core.Models;

namespace PSI.Core;

public static class CatalogSearch
{
    public static Capability[] Search(
        CapabilityCatalog catalog,
        string? query = null,
        string? module = null,
        string? commandType = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        return catalog.Capabilities
            .Where(capability =>
                (string.IsNullOrWhiteSpace(query) ||
                 capability.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 (capability.Module?.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)) &&
                (string.IsNullOrWhiteSpace(module) ||
                 string.Equals(capability.Module?.Name, module, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(commandType) ||
                 string.Equals(capability.CommandType, commandType, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(capability => capability.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(capability => capability.Module?.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static Capability[] Inspect(CapabilityCatalog catalog, string commandName, string? module = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);

        return catalog.Capabilities
            .Where(capability =>
                string.Equals(capability.Name, commandName, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(module) ||
                 string.Equals(capability.Module?.Name, module, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(capability => capability.Module?.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}