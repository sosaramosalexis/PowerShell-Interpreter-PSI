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
            return Task.FromResult(ExecutionResult.Success("ok"));
        }
    }

    [Fact]
    public async Task DenialNeverExecutesAndReturnsStructuredSafeOutcome()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(new DenyAllAuthorizer(), executor);
        var result = await coordinator.RunAsync(Operation(), "caller");

        Assert.False(result.Succeeded);
        Assert.Equal(ExecutionStatus.AuthorizationDenied, result.Status);
        Assert.Equal("authorization_denied", result.ErrorCode);
        Assert.Equal("The operation is not authorized.", result.Error);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task AllowExecutesOnceAndReturnsSuccess()
    {
        var executor = new Executor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);
        var result = await coordinator.RunAsync(Operation(), "caller");

        Assert.True(result.Succeeded);
        Assert.Equal(ExecutionStatus.Succeeded, result.Status);
        Assert.Equal("ok", result.Output);
        Assert.Null(result.Error);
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
    public async Task ExecutorExceptionReturnsSanitizedFailure()
    {
        var executor = new ThrowingExecutor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);

        var result = await coordinator.RunAsync(Operation(), "caller");

        Assert.False(result.Succeeded);
        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("execution_failed", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.DoesNotContain("secret", result.Error);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task AdapterFailureDetailsAreNotExposed()
    {
        var executor = new FailedResultExecutor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);

        var result = await coordinator.RunAsync(Operation(), "caller");

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("adapter_failed", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.Null(result.Output);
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

    [Fact]
    public async Task SameOperationInstanceCannotBeSubmittedTwice()
    {
        var operation = Operation();
        var executor = new Executor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);

        var first = await coordinator.RunAsync(operation, "caller");
        var second = await coordinator.RunAsync(operation, "caller");

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(ExecutionStatus.SubmissionRejected, second.Status);
        Assert.Equal("submission_already_used", second.ErrorCode);
        Assert.Equal("This operation instance has already been submitted.", second.Error);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task ConcurrentSubmissionsOfSameOperationExecuteAtMostOnce()
    {
        var operation = Operation();
        var executor = new Executor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);

        var results = await Task.WhenAll(
            coordinator.RunAsync(operation, "caller"),
            coordinator.RunAsync(operation, "caller"));

        Assert.Single(results.Where(result => result.Succeeded));
        Assert.Single(results.Where(result => result.Status == ExecutionStatus.SubmissionRejected));
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task CancellationDuringExecutionIsForwardedToExecutor()
    {
        using var cancellation = new CancellationTokenSource();
        var executor = new CancellableExecutor();
        var coordinator = new OperationCoordinator(
            new Authorizer(() => new(AuthorizationDecision.Allowed, "test")), executor);

        var execution = coordinator.RunAsync(Operation(), "caller", cancellation.Token);
        await executor.Started.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        Assert.Equal(cancellation.Token, executor.ReceivedToken);
        Assert.Equal(1, executor.Calls);
    }

    private sealed class ThrowingExecutor : IOperationExecutor
    {
        public int Calls { get; private set; }
        public Task<ExecutionResult> ExecuteAsync(ValidatedOperation operation, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("secret infrastructure detail");
        }
    }

    private sealed class FailedResultExecutor : IOperationExecutor
    {
        public Task<ExecutionResult> ExecuteAsync(ValidatedOperation operation, CancellationToken cancellationToken) =>
            Task.FromResult(new ExecutionResult(false, "sensitive output", "secret adapter detail"));
    }

    private sealed class CancellableExecutor : IOperationExecutor
    {
        public TaskCompletionSource<bool> Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls { get; private set; }
        public CancellationToken ReceivedToken { get; private set; }

        public async Task<ExecutionResult> ExecuteAsync(
            ValidatedOperation operation, CancellationToken cancellationToken)
        {
            Calls++;
            ReceivedToken = cancellationToken;
            Started.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return ExecutionResult.Success("unexpected");
        }
    }
}
