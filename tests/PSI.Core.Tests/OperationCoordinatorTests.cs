using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class OperationCoordinatorTests
{
    private static ValidatedOperation Operation() =>
        new("Get-Service", null, "Name", new Dictionary<string, JsonElement>());

    private sealed class Authorizer(Func<AuthorizationResult> decide) : IOperationAuthorizer
    {
        public AuthorizationResult Authorize(ValidatedOperation operation, string callerId) => decide();
    }

    private sealed class Executor : IOperationExecutor
    {
        public int Calls { get; private set; }
        public Task<ExecutionResult> ExecuteAsync(ValidatedOperation operation, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ExecutionResult(true, "ok", null));
        }
    }

    [Fact]
    public async Task DenialNeverExecutes()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(new DenyAllAuthorizer(), executor);
        var result = await coordinator.RunAsync(Operation(), "caller");
        Assert.False(result.Succeeded);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task AllowExecutesOnce()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);
        Assert.True((await coordinator.RunAsync(Operation(), "caller")).Succeeded);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task AuthorizationFailureNeverExecutes()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => throw new InvalidOperationException()), executor);
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RunAsync(Operation(), "caller"));
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task CancellationDuringAuthorizationNeverExecutes()
    {
        using var cancellation = new CancellationTokenSource();
        var executor = new Executor();
        var coordinator = new OperationCoordinator(new Authorizer(() =>
        {
            cancellation.Cancel();
            return new(AuthorizationDecision.Allowed, "test");
        }), executor);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            coordinator.RunAsync(Operation(), "caller", cancellation.Token));
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task PreCancelledRequestNeverExecutes()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(new DenyAllAuthorizer(), executor);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            coordinator.RunAsync(Operation(), "caller", new CancellationToken(true)));
        Assert.Equal(0, executor.Calls);
    }
}
