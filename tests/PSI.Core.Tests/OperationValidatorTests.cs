using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class OperationValidatorTests
{
    private static readonly CapabilityCatalog Catalog = new(
        "1.0",
        new RuntimeInfo("Core", "7.4", "Linux", "pwsh"),
        DateTimeOffset.UnixEpoch,
        true,
        [
            new Capability("Get-Thing", "Cmdlet", new ModuleInfo("Example.Module", "1.0"),
            [
                new ParameterSet("ByName",
                [
                    new ParameterInfo("Name", "System.String", true, ["N"]),
                    new ParameterInfo("Force", "System.Management.Automation.SwitchParameter", false, [])
                ]),
                new ParameterSet("ById",
                [
                    new ParameterInfo("Id", "System.Int32", true, []),
                    new ParameterInfo("Include", "System.String[]", false, [])
                ])
            ], "PowerShell", DateTimeOffset.UnixEpoch),
            new Capability("Set-Thing", "Function", new ModuleInfo("Example.Module", "1.0"),
                [new ParameterSet("__AllParameterSets", [])], "PowerShell", DateTimeOffset.UnixEpoch),
            new Capability("Get-Thing", "Function", new ModuleInfo("Other.Module", "2.0"),
                [new ParameterSet("__AllParameterSets", [])], "PowerShell", DateTimeOffset.UnixEpoch)
        ],
        []);

    [Fact]
    public void ValidatesAndNormalizesParameterAliases()
    {
        using var document = JsonDocument.Parse("""{"N":"alpha","Force":true}""");
        var request = new OperationRequest("Get-Thing", ToArguments(document), "Example.Module");

        var result = OperationValidator.Validate(Catalog, request);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Operation);
        Assert.Equal("ByName", result.Operation.ParameterSetName);
        Assert.Contains("Name", result.Operation.Arguments.Keys);
        Assert.DoesNotContain("N", result.Operation.Arguments.Keys);
    }

    [Fact]
    public void RejectsMissingMandatoryParameters()
    {
        using var document = JsonDocument.Parse("""{"Force":true}""");
        var result = OperationValidator.Validate(Catalog,
            new OperationRequest("Get-Thing", ToArguments(document), "Example.Module", "ByName"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "MissingRequiredParameter");
    }

    [Fact]
    public void RejectsUnknownParameters()
    {
        using var document = JsonDocument.Parse("""{"Name":"alpha","Unexpected":1}""");
        var result = OperationValidator.Validate(Catalog,
            new OperationRequest("Get-Thing", ToArguments(document), "Example.Module", "ByName"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "UnknownParameter");
    }

    [Fact]
    public void RejectsIncorrectPrimitiveAndArrayTypes()
    {
        using var wrongPrimitive = JsonDocument.Parse("""{"Name":42}""");
        var primitiveResult = OperationValidator.Validate(Catalog,
            new OperationRequest("Get-Thing", ToArguments(wrongPrimitive), "Example.Module", "ByName"));
        Assert.Contains(primitiveResult.Issues, issue => issue.Code == "ParameterTypeMismatch");

        using var wrongArray = JsonDocument.Parse("""{"Id":4,"Include":"one"}""");
        var arrayResult = OperationValidator.Validate(Catalog,
            new OperationRequest("Get-Thing", ToArguments(wrongArray), "Example.Module", "ById"));
        Assert.Contains(arrayResult.Issues, issue => issue.Code == "ParameterTypeMismatch");
    }

    [Fact]
    public void RequiresParameterSetWhenArgumentsFitMoreThanOne()
    {
        var capability = Catalog.Capabilities[1] with
        {
            Name = "Get-Thing",
            ParameterSets =
            [
                new ParameterSet("SetA", [new ParameterInfo("Name", "System.String", false, [])]),
                new ParameterSet("SetB", [new ParameterInfo("Name", "System.String", false, [])])
            ]
        };
        var catalog = Catalog with { Capabilities = [capability] };
        using var document = JsonDocument.Parse("""{"Name":"alpha"}""");

        var result = OperationValidator.Validate(catalog,
            new OperationRequest("Get-Thing", ToArguments(document), "Example.Module"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "ParameterSetAmbiguous");
    }

    [Fact]
    public void RejectsUnknownAndAmbiguousCommands()
    {
        using var document = JsonDocument.Parse("{}");
        var args = ToArguments(document);

        var missing = OperationValidator.Validate(Catalog, new OperationRequest("No-Such-Command", args));
        Assert.Contains(missing.Issues, issue => issue.Code == "CommandNotFound");

        var ambiguous = OperationValidator.Validate(Catalog, new OperationRequest("Get-Thing", args));
        Assert.Contains(ambiguous.Issues, issue => issue.Code == "CommandAmbiguous");
    }

    private static Dictionary<string, JsonElement> ToArguments(JsonDocument document) =>
        document.RootElement.EnumerateObject().ToDictionary(
            property => property.Name,
            property => property.Value.Clone(),
            StringComparer.OrdinalIgnoreCase);
}