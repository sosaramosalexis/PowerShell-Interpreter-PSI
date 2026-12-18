using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Persists complete, validated catalogs. Writes are staged beside the destination
/// and moved into place only after serialization and disk writing succeed.
/// </summary>
public sealed class CatalogStore
{
    public async Task<CapabilityCatalog> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        var json = await File.ReadAllTextAsync(Path.GetFullPath(path), cancellationToken);
        return CatalogJson.Deserialize(json);
    }

    public async Task SaveAsync(
        string path,
        CapabilityCatalog catalog,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (!catalog.IsComplete)
            throw new InvalidOperationException("Refusing to replace the stored catalog with an incomplete discovery result.");

        // Round-trip validation prevents malformed or unsupported data from replacing
        // the last known-good catalog.
        var json = CatalogJson.Serialize(catalog);
        _ = CatalogJson.Deserialize(json);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Catalog path must include a directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}