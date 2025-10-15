namespace Host.Tests;
using System.Text.Json;
using Host.Logging;
using Xunit;

public class VerifierAuditTests
{
    private sealed class BufferingAuditLogger : IAuditLogger
    {
        public List<AuditEvent> Events { get; } = new();
        public void Write(AuditEvent ev) => Events.Add(ev);
    }

    [Fact]
    public void Verify_LogsFail_OnHashMismatch()
    {
        var audit = new BufferingAuditLogger();
        var m = CreateManifest(sha256: "sha256:deadbeef"); // 実際のbytesとは不一致
        var bytes = new byte[] { 1, 2, 3 };

        var ok = Verifier.Verify(m, bytes, audit);
        Assert.False(ok);

        var ev = Assert.Single(audit.Events, e => e.EventType == "verify_failed");
        Assert.Equal("fail", ev.Result);
        Assert.Equal("hash_mismatch", ev.Reason);
        Assert.Equal(m.id, ev.ManifestId);
    }

    private static Manifest CreateManifest(string sha256)
    {
        return new Manifest(
            id: "Test.Mod",
            iface: "IPriceProvider:v1",
            version: "1.0.0",
            assembly: "dummy.dll",
            type: "Dummy",
            sha256: sha256,
            sig: "",
            kid: "k1",
            capabilities: Array.Empty<string>(),
            country: "US",
            config: JsonDocument.Parse("{}").RootElement
        );
    }
}