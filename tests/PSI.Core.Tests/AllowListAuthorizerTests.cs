using System.Text.Json;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class AllowListAuthorizerTests
{
    private static ValidatedOperation Operation(string command = "Get-Service", string? module = "Microsoft.PowerShell.Management", string set = "Name") =>
        new(command, module, set, new Dictionary<string, JsonElement>());

    private static OperationGrant Grant() => new("caller", "Get-Service", "Microsoft.PowerShell.Management", "Name");

    [Fact]
    public void ExplicitGrantMatchesMetadataIgnoringPowerShellCase()
    {
        var policy = new AllowListAuthorizer(new[] { Grant() });
        Assert.Equal(AuthorizationDecision.Allowed,
            policy.Authorize(Operation("get-service", "microsoft.powershell.management", "name"), "caller").Decision);
    }

    [Fact]
    public void DifferentIdentityCommandModuleOrSetIsDenied()
    {
        var policy = new AllowListAuthorizer(new[] { Grant() });
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation(), "Caller").Decision);
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation("Set-Service"), "caller").Decision);
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation(module: null), "caller").Decision);
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation(set: "Other"), "caller").Decision);
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation(), " ").Decision);
    }

    [Fact]
    public void EmptyPolicyDeniesAndSourceListCannotChangePolicy()
    {
        var grants = new List<OperationGrant>();
        var policy = new AllowListAuthorizer(grants);
        grants.Add(Grant());
        Assert.Equal(AuthorizationDecision.Denied, policy.Authorize(Operation(), "caller").Decision);
    }

    [Fact]
    public void IncompleteGrantIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new AllowListAuthorizer(new[] { new OperationGrant("", "Get-Service", null, "Name") }));
    }
}
