using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Exchanges serialized protocol messages with an Executioner. Implementations
/// must use an authenticated, trusted channel before being used outside tests.
/// </summary>
public interface IExecutionerTransport
{
    Task<string> ExchangeAsync(string requestJson, CancellationToken cancellationToken);
}

/// <summary>
/// Adapts the existing in-process executor seam to the versioned Executioner
/// JSON contract. This class does not provide a transport or execute PowerShell.
/// </summary>
public sealed class ExecutionerProtocolExecutor : IOperationExecutor
{
    private readonly IExecutionerTransport _transport;
    private readonly Func<string> _correlationIdFactory;

    public ExecutionerProtocolExecutor(
        IExecutionerTransport transport,
        Func<string>? correlationIdFactory = null)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _correlationIdFactory = correlationIdFactory ?? (() => Guid.NewGuid().ToString("N"));
    }

    public async Task<ExecutionResult> ExecuteAsync(
        ValidatedOperation operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        string requestJson;
        string correlationId;
        try
        {
            correlationId = _correlationIdFactory();
            var request = new ExecutionerRequestEnvelope(
                ExecutionerProtocolValidator.CurrentProtocolVersion,
                correlationId,
                ExecutionerOperation.FromValidatedOperation(operation));

            requestJson = ExecutionerProtocolJson.SerializeRequest(request);
        }
        catch (Exception)
        {
            // Preparation failures must not expose factory, model, or serializer diagnostics.
            // If caller cancellation raced with preparation, preserve cancellation semantics.
            cancellationToken.ThrowIfCancellationRequested();
            return ExecutionResult.Failure("invalid_executioner_request");
        }

        string responseJson;
        try
        {
            responseJson = await _transport.ExchangeAsync(requestJson, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // If the caller cancelled while the transport was failing, cancellation wins.
            cancellationToken.ThrowIfCancellationRequested();

            // Transport exceptions may contain endpoint details or sensitive diagnostics.
            return ExecutionResult.Failure();
        }

        // A transport may complete successfully after caller cancellation raced with it.
        // Do not turn that late response into an execution result.
        cancellationToken.ThrowIfCancellationRequested();

        ExecutionerResponseEnvelope response;
        try
        {
            response = ExecutionerProtocolJson.DeserializeResponse(responseJson);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return ExecutionResult.Failure("invalid_executioner_response");
        }

        if (!string.Equals(correlationId, response.CorrelationId, StringComparison.Ordinal))
            return ExecutionResult.Failure("correlation_mismatch");

        return response.Outcome switch
        {
            ExecutionerOutcome.Succeeded => ExecutionResult.Success(response.Output),
            ExecutionerOutcome.AuthorizationDenied => ExecutionResult.AuthorizationDenied(),
            ExecutionerOutcome.SubmissionRejected => ExecutionResult.SubmissionRejected(),
            _ => ExecutionResult.Failure()
        };
    }
}
