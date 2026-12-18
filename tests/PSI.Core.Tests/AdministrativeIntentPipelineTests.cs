using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using PSI.Core.TaskPacks;
using Xunit;

namespace PSI.Core.Tests;

public class AdministrativeIntentPipelineTests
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
    public async Task PassesNaturalLanguageToResolverAndValidatesItsProposal()
    {
        const string request = "Can you check whether alexis@example.com is enabled in Entra?";
        using var inputs = JsonDocument.Parse("""{"userIdentifier":"alexis@example.com"}""");
        var resolver = new StubResolver(new IntentResolution(
            IntentResolutionStatus.Proposal,
            new TaskProposal("entra.user.lookup",
                inputs.RootElement.EnumerateObject().ToDictionary(
                    p => p.Name, p => p.Value.Clone())),
            []));
        var pipeline = new AdministrativeIntentPipeline(resolver);

        var result = await pipeline.PlanAsync(request, EntraIdTaskPack.Create(),
            CreateCapabilityCatalog());

        Assert.Equal(request, resolver.ReceivedRequest);
        Assert.Equal(TaskPlanStatus.Ready, result.Status);
        Assert.Equal("entra.user.lookup", result.TaskId);
        Assert.Equal("alexis@example.com", result.Operation!.Arguments["UserId"].GetString());
    }

    [Fact]
    public async Task MissingInformationReturnsClarificationWithoutPlanning()
    {
        var resolver = new StubResolver(new IntentResolution(
            IntentResolutionStatus.ClarificationRequired, null,
            ["Which user should I check?"]));
        var result = await new AdministrativeIntentPipeline(resolver).PlanAsync(
            "Check whether the account is enabled.", EntraIdTaskPack.Create(),
            CreateCapabilityCatalog());

        Assert.Equal(TaskPlanStatus.ClarificationRequired, result.Status);
        Assert.Equal(["Which user should I check?"], result.MissingInputs);
        Assert.Null(result.Operation);
    }

    [Fact]
    public async Task UnsupportedIntentIsRejectedWithoutGuessing()
    {
        var resolver = new StubResolver(new IntentResolution(
            IntentResolutionStatus.Unsupported, null, []));
        var result = await new AdministrativeIntentPipeline(resolver).PlanAsync(
            "Create a new tenant-wide conditional access policy.",
            EntraIdTaskPack.Create(), CreateCapabilityCatalog());

        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "IntentUnsupported");
    }

    [Fact]
    public async Task ResolverCannotBypassTaskPlannerValidation()
    {
        using var inputs = JsonDocument.Parse("""{"userIdentifier":"alexis@example.com","isAdmin":true}""");
        var resolver = new StubResolver(new IntentResolution(
            IntentResolutionStatus.Proposal,
            new TaskProposal("entra.user.lookup",
                inputs.RootElement.EnumerateObject().ToDictionary(
                    p => p.Name, p => p.Value.Clone())),
            []));
        var result = await new AdministrativeIntentPipeline(resolver).PlanAsync(
            "Make this user an administrator.", EntraIdTaskPack.Create(),
            CreateCapabilityCatalog());

        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "UnexpectedTaskInput");
        Assert.Null(result.Operation);
    }

    [Fact]
    public async Task EmptyRequestIsRejectedBeforeResolverIsCalled()
    {
        var resolver = new StubResolver(new IntentResolution(
            IntentResolutionStatus.Unsupported, null, []));
        var result = await new AdministrativeIntentPipeline(resolver).PlanAsync(
            "  ", EntraIdTaskPack.Create(), CreateCapabilityCatalog());

        Assert.Equal(TaskPlanStatus.Rejected, result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "IntentRequestRequired");
        Assert.Null(resolver.ReceivedRequest);
    }

    private sealed class StubResolver(IntentResolution resolution) : ITaskIntentResolver
    {
        public string? ReceivedRequest { get; private set; }

        public Task<IntentResolution> ResolveAsync(
            string userRequest,
            AdministrativeTaskCatalog taskCatalog,
            CancellationToken cancellationToken = default)
        {
            ReceivedRequest = userRequest;
            return Task.FromResult(resolution);
        }
    }
}
