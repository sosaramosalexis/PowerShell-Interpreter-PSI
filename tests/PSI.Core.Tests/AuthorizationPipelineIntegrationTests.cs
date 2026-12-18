using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class AuthorizationPipelineIntegrationTests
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
                    new ParameterInfo("Name", "System.String", true, ["N"])
                ])
            ], "PowerShell", DateTimeOffset.UnixEpoch)
        ],
        []);

    private static OperationValidationResult Validate(string name) =>
        OperationValidator.Validate(Catalog, new OperationRequest(
            "Get-Thing",
            new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["Name"] = JsonSerializer.SerializeToElement(name)
            },
            "Example.Module",
            "ByName"));

    private static IOperationAuthorizer CreatePolicy(string expectedName, IAuthorizationAuditSink sink)
    {
        using var expectedDocument = JsonDocument.Parse(JsonSerializer.Serialize(new { Name = expectedName }));
        var expected = expectedDocument.RootElement.EnumerateObject().ToDictionary(
            property => property.Name, property => property.Value.Clone(), StringComparer.OrdinalIgnoreCase);

        var grants = new AllowListAuthorizer([
            new OperationGrant("integration-caller", "Get-Thing", "Example.Module", "ByName")
        ]);
        var restricted = new ArgumentRestrictedAuthorizer(grants, expected);
        return new AuditedAuthorizer(restricted, sink);
    }

    private sealed class RecordingSink : IAuthorizationAuditSink
    {
        public List<AuthorizationAuditEvent> Entries { get; } = [];
        public bool Fail { get; init; }

        public void Write(AuthorizationAuditEvent entry)
        {
            if (Fail) throw new InvalidOperationException("Audit unavailable.");
            Entries.Add(entry);
        }
    }

    private sealed class RecordingExecutor : IOperationExecutor
    {
        public int Calls { get; private set; }
        public ValidatedOperation? ReceivedOperation { get; private set; }
        public ScalarBindingPlan? BindingPlan { get; private set; }

        public Task<ExecutionResult> ExecuteAsync(ValidatedOperation operation, CancellationToken cancellationToken)
        {
            Calls++;
            ReceivedOperation = operation;
            BindingPlan = ScalarBindingPlan.Create(operation);
            return Task.FromResult(new ExecutionResult(true, "simulated", null));
        }
    }

    [Fact]
    public async Task ValidatedGrantedAndAuditedOperationReachesExecutorOnce()
    {
        var validation = Validate("alpha");
        Assert.True(validation.IsValid);
        Assert.NotNull(validation.Operation);

        var sink = new RecordingSink();
        var executor = new RecordingExecutor();
        var coordinator = new OperationCoordinator(CreatePolicy("alpha", sink), executor);

        var result = await coordinator.RunAsync(validation.Operation!, "integration-caller");

        Assert.True(result.Succeeded);
        Assert.Equal(1, executor.Calls);
        Assert.Same(validation.Operation, executor.ReceivedOperation);
        Assert.Equal("alpha", executor.BindingPlan!.Parameters["Name"]);
        var audit = Assert.Single(sink.Entries);
        Assert.Equal(AuthorizationDecision.Allowed, audit.Decision);
        Assert.Equal("Get-Thing", audit.CommandName);
    }

    [Fact]
    public async Task ArgumentMismatchIsAuditedAsDeniedAndNeverExecutes()
    {
        var validation = Validate("unapproved");
        Assert.True(validation.IsValid);
        Assert.NotNull(validation.Operation);

        var sink = new RecordingSink();
        var executor = new RecordingExecutor();
        var coordinator = new OperationCoordinator(CreatePolicy("alpha", sink), executor);

        var result = await coordinator.RunAsync(validation.Operation!, "integration-caller");

        Assert.False(result.Succeeded);
        Assert.Equal(0, executor.Calls);
        Assert.Equal(AuthorizationDecision.Denied, Assert.Single(sink.Entries).Decision);
    }

    [Fact]
    public async Task AuditSinkFailureStopsPipelineBeforeExecutor()
    {
        var validation = Validate("alpha");
        Assert.True(validation.IsValid);
        Assert.NotNull(validation.Operation);

        var executor = new RecordingExecutor();
        var coordinator = new OperationCoordinator(
            CreatePolicy("alpha", new RecordingSink { Fail = true }), executor);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.RunAsync(validation.Operation!, "integration-caller"));

        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task InvalidRequestNeverProducesAnOperationForAuthorization()
    {
        var invalid = OperationValidator.Validate(Catalog,
            new OperationRequest("Get-Thing", new Dictionary<string, JsonElement>(), "Example.Module", "ByName"));

        Assert.False(invalid.IsValid);
        Assert.Null(invalid.Operation);
    }
}
