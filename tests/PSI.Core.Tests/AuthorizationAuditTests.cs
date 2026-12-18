using System.Text.Json;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class AuthorizationAuditTests
{
    private sealed class Sink : IAuthorizationAuditSink
    {
        public AuthorizationAuditEvent? Entry { get; private set; }
        public bool Fail { get; init; }
        public void Write(AuthorizationAuditEvent entry)
        {
            if (Fail) throw new InvalidOperationException("Audit unavailable");
            Entry = entry;
        }
    }

    private static ValidatedOperation Operation() => new("Get-Service", null, "Name",
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("{\"Name\":\"secret-value\"}")!);

    [Fact]
    public void DenialIsRecordedWithoutArgumentValues()
    {
        var sink = new Sink();
        var result = new AuditedAuthorizer(new DenyAllAuthorizer(), sink).Authorize(Operation(), "caller");
        Assert.Equal(AuthorizationDecision.Denied, result.Decision);
        Assert.NotNull(sink.Entry);
        Assert.Equal("caller", sink.Entry!.CallerId);
        Assert.Equal(AuthorizationDecision.Denied, sink.Entry.Decision);
        Assert.DoesNotContain("secret-value", JsonSerializer.Serialize(sink.Entry));
    }

    [Fact]
    public void SinkFailurePropagates()
    {
        var authorizer = new AuditedAuthorizer(new DenyAllAuthorizer(), new Sink { Fail = true });
        Assert.Throws<InvalidOperationException>(() => authorizer.Authorize(Operation(), "caller"));
    }
}
