using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using PSI.Core.TaskPacks;
using Xunit;

namespace PSI.Core.Tests;

public class AdministrativeTaskPlannerTests
{
    private static CapabilityCatalog CreateCapabilityCatalog() =>
        new("1.0", new RuntimeInfo("Core", "7.4", "Linux", "pwsh"),
            DateTimeOffset.UnixEpoch, true,
        [
            new Capability("Get-MgUser", "Function",
                new ModuleInfo("Microsoft.Graph.Users", "2.25.0"),
                [
                    new ParameterSet("Get",
                    [
                        new ParameterInfo("UserId", "System.String", true, []),
                        new ParameterInfo("Property", "System.String[]", false, [])
                    ])
                ], "TestFixture", DateTimeOffset.UnixEpoch)
        ], []);

    [Fact]
    public void EntraUserLookupBuildsValidatedReadOnlyOperation()
    {
        using var inputs = JsonDocument.Parse("""{"userIdentifier":"alexis@example.com"}""");
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            CreateCapabilityCatalog(), new TaskProposal("entra.user.lookup", ToDictionary(inputs)));

        Assert.Equal(TaskPlanStatus.Ready, result.Status);
        Assert.Equal(TaskRiskClass.ReadOnly, result.RiskClass);
        Assert.NotNull(result.Operation);
        Assert.Equal("Get-MgUser", result.Operation.CommandName);
        Assert.Equal("Microsoft.Graph.Users", result.Operation.ModuleName);
        Assert.Equal("Get", result.Operation.ParameterSetName);
        Assert.Equal("alexis@example.com", result.Operation.Arguments["UserId"].GetString());
        Assert.Equal(JsonValueKind.Array, result.Operation.Arguments["Property"].ValueKind);
        Assert.Contains(result.Operation.Arguments["Property"].EnumerateArray(),
            property => property.GetString() == "accountEnabled");
    }

    [Fact]
    public void MissingRequiredUserIdentifierRequestsClarification()
    {
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            CreateCapabilityCatalog(), new TaskProposal("entra.user.lookup", []));
        Assert.Equal(TaskPlanStatus.ClarificationRequired, result.Status);
        Assert.Equal(["userIdentifier"], result.MissingInputs);
        Assert.Null(result.Operation);
    }

    [Fact]
    public void UnknownTaskIsRejectedInsteadOfGuessing()
    {
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            CreateCapabilityCatalog(), new TaskProposal("entra.user.disable", []));
        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "TaskNotFound");
    }

    [Fact]
    public void UnknownTaskInputIsRejected()
    {
        using var inputs = JsonDocument.Parse("""{"userIdentifier":"alexis@example.com","tenantId":"untrusted"}""");
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            CreateCapabilityCatalog(), new TaskProposal("entra.user.lookup", ToDictionary(inputs)));
        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "UnexpectedTaskInput");
    }

    [Fact]
    public void WrongTaskInputTypeIsRejected()
    {
        using var inputs = JsonDocument.Parse("""{"userIdentifier":42}""");
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            CreateCapabilityCatalog(), new TaskProposal("entra.user.lookup", ToDictionary(inputs)));
        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "TaskInputTypeMismatch");
    }

    [Fact]
    public void MissingDiscoveredCapabilityIsRejected()
    {
        using var inputs = JsonDocument.Parse("""{"userIdentifier":"alexis@example.com"}""");
        var emptyCatalog = CreateCapabilityCatalog() with { Capabilities = [] };
        var result = AdministrativeTaskPlanner.Plan(EntraIdTaskPack.Create(),
            emptyCatalog, new TaskProposal("entra.user.lookup", ToDictionary(inputs)));
        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "CommandNotFound");
    }

    private static Dictionary<string, JsonElement> ToDictionary(JsonDocument document) =>
        document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone());
}
