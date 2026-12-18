using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

public static class CatalogJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string Serialize(CapabilityCatalog catalog) =>
        JsonSerializer.Serialize(catalog, Options);

    public static CapabilityCatalog Deserialize(string json)
    {
        var catalog = JsonSerializer.Deserialize<CapabilityCatalog>(json, Options)
            ?? throw new JsonException("Catalog cannot be null.");
        if (catalog.SchemaVersion != "1.0")
            throw new JsonException("Unsupported catalog schema version.");
        if (catalog.Runtime is null || catalog.Capabilities is null || catalog.Warnings is null)
            throw new JsonException("Missing required catalog fields.");
        return catalog;
    }
}
