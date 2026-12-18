using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class CatalogStoreTests
{
    [Fact]
    public async Task SaveAndLoadPreserveCatalog()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "catalog.json");
        var catalog = CreateCatalog();
        var store = new CatalogStore();

        await store.SaveAsync(path, catalog);
        var loaded = await store.LoadAsync(path);

        Assert.Equal(CatalogJson.Serialize(catalog), CatalogJson.Serialize(loaded));
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public async Task IncompleteRefreshDoesNotReplaceExistingCatalog()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "catalog.json");
        var store = new CatalogStore();
        var original = CreateCatalog();
        await store.SaveAsync(path, original);

        var incomplete = original with { IsComplete = false, Warnings = ["Discovery incomplete"] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(path, incomplete));

        var loaded = await store.LoadAsync(path);
        Assert.Equal(CatalogJson.Serialize(original), CatalogJson.Serialize(loaded));
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    private static CapabilityCatalog CreateCatalog() => new(
        "1.0",
        new RuntimeInfo("Core", "7.4", "Linux", "/usr/bin/pwsh"),
        DateTimeOffset.UnixEpoch,
        true,
        [new Capability("Get-Thing", "Cmdlet", new ModuleInfo("Example", "1.0"),
            [new ParameterSet("__AllParameterSets", [new ParameterInfo("Name", "String", true, ["N"])])],
            "PowerShell", DateTimeOffset.UnixEpoch)],
        []);
}