using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class CatalogSearchTests
{
    private static readonly CapabilityCatalog Catalog = new(
        "1.0",
        new RuntimeInfo("Core", "7.4", "Linux", "pwsh"),
        DateTimeOffset.UnixEpoch,
        true,
        [
            new Capability("Get-Thing", "Cmdlet", new ModuleInfo("Example.Module", "1.0"), [], "PowerShell", DateTimeOffset.UnixEpoch),
            new Capability("Set-Thing", "Function", new ModuleInfo("Other.Module", "2.0"), [], "PowerShell", DateTimeOffset.UnixEpoch),
            new Capability("Get-Thing", "Function", new ModuleInfo("Other.Module", "2.0"), [], "PowerShell", DateTimeOffset.UnixEpoch)
        ],
        []);

    [Fact]
    public void SearchMatchesNamesAndModulesWithoutCaseSensitivity()
    {
        var results = CatalogSearch.Search(Catalog, "example");
        Assert.Single(results);
        Assert.Equal("Get-Thing", results[0].Name);
    }

    [Fact]
    public void SearchAppliesModuleAndTypeFilters()
    {
        var results = CatalogSearch.Search(Catalog, "thing", "other.module", "function");
        Assert.Equal(2, results.Length);
    }

    [Fact]
    public void InspectSupportsDuplicateNamesAndModuleDisambiguation()
    {
        Assert.Equal(2, CatalogSearch.Inspect(Catalog, "get-thing").Length);
        var result = Assert.Single(CatalogSearch.Inspect(Catalog, "GET-THING", "example.module"));
        Assert.Equal("Example.Module", result.Module!.Name);
    }
}