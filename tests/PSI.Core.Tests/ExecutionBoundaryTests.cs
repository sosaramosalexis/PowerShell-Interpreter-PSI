using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ExecutionBoundaryTests
{
    [Fact]
    public void DefaultAuthorizerDeniesEvenValidatedOperations()
    {
        var operation = new ValidatedOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement>());
        var result = new DenyAllAuthorizer().Authorize(operation, "test-caller");
        Assert.Equal(AuthorizationDecision.Denied, result.Decision);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void NullOperationIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DenyAllAuthorizer().Authorize(null!, "test-caller"));
    }
}
