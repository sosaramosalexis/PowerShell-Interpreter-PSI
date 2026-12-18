using System.Text.Json;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ValidatedOperationTests
{
    [Fact]
    public void SnapshotDoesNotChangeWhenSourceIsModifiedOrDisposed()
    {
        var document = JsonDocument.Parse("[1,2]");
        var source = new Dictionary<string, JsonElement> { ["Name"] = document.RootElement };
        var operation = new ValidatedOperation("Get-Service", null, "Name", source);
        source.Clear();
        document.Dispose();

        Assert.Equal(2, operation.Arguments["name"].GetArrayLength());
        Assert.Equal(1, operation.Arguments["Name"][0].GetInt32());
    }

    [Fact]
    public void ArgumentsCannotBeModifiedThroughDictionaryInterface()
    {
        var operation = new ValidatedOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement> { ["Name"] = JsonSerializer.SerializeToElement("example") });
        var dictionary = Assert.IsAssignableFrom<IDictionary<string, JsonElement>>(operation.Arguments);
        Assert.Throws<NotSupportedException>(() => dictionary.Clear());
    }
}
