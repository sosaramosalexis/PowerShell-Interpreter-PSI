using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class CatalogJsonTests
{
    [Fact]
    public void RoundTripPreservesRuntimeAndCompleteness()
    {
        var catalog = new CapabilityCatalog("1.0",
            new RuntimeInfo("Core", "7.4", "Linux", "/usr/bin/pwsh"),
            DateTimeOffset.UnixEpoch, false, [], ["Module unavailable"]);
        var restored = CatalogJson.Deserialize(CatalogJson.Serialize(catalog));
        Assert.Equal(catalog.Runtime, restored.Runtime);
        Assert.False(restored.IsComplete);
        Assert.Equal(catalog.Warnings, restored.Warnings);
    }

    [Fact]
    public void RejectsUnknownSchema()
    {
        var catalog = new CapabilityCatalog("2.0",
            new RuntimeInfo("Core", "7.4", "Linux", "pwsh"),
            DateTimeOffset.UnixEpoch, true, [], []);
        Assert.Throws<JsonException>(() => CatalogJson.Deserialize(CatalogJson.Serialize(catalog)));
    }

    [Fact]
    public void RejectsMissingRuntime()
    {
        Assert.Throws<JsonException>(() => CatalogJson.Deserialize(
            """{"schemaVersion":"1.0","capabilities":[],"warnings":[]}"""));
    }
}
