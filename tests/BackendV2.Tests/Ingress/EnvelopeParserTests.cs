using System.Text;
using System.Text.Json;
using BackendV2.Gateway.Ingress;

namespace BackendV2.Tests.Ingress;

public class EnvelopeParserTests
{
    private static EnvelopeOutcome Parse(string json, int topicGateway, out EnvelopeInfo info)
    {
        using var doc = JsonDocument.Parse(json);
        return EnvelopeParser.Validate(doc.RootElement, topicGateway, out info);
    }

    [Fact]
    public void Valid_envelope_exposes_the_keys()
    {
        var outcome = Parse("""{"v":"1.2","gw":3,"boot":17,"seq":40213,"ts":1766300000123,"extra":[1]}""", 3, out var info);

        Assert.Equal(EnvelopeOutcome.Ok, outcome);
        Assert.Equal(new EnvelopeInfo("1.2", 1, 2, 3, 17, 40213, 1766300000123), info);
    }

    [Fact]
    public void Major_mismatch_wins_over_other_missing_keys()
    {
        Assert.Equal(EnvelopeOutcome.VersionMismatch, Parse("""{"v":"2.0"}""", 1, out _));
    }

    [Fact]
    public void Garbled_version_is_a_version_mismatch()
    {
        Assert.Equal(EnvelopeOutcome.VersionMismatch, Parse("""{"v":"banana","gw":1,"boot":1,"seq":1,"ts":1}""", 1, out _));
    }

    [Fact]
    public void Null_value_counts_as_missing()
    {
        Assert.Equal(EnvelopeOutcome.MissingKey, Parse("""{"v":"1.0","gw":1,"boot":null,"seq":1,"ts":1}""", 1, out _));
    }

    [Fact]
    public void Wrong_type_is_undecodable()
    {
        Assert.Equal(EnvelopeOutcome.Undecodable, Parse("""{"v":"1.0","gw":"one","boot":1,"seq":1,"ts":1}""", 1, out _));
    }

    [Fact]
    public void Open_rejects_bad_json_and_non_objects()
    {
        Assert.False(EnvelopeParser.TryOpen(Encoding.UTF8.GetBytes("{oops"), out var a));
        Assert.Null(a);
        Assert.False(EnvelopeParser.TryOpen(Encoding.UTF8.GetBytes("[]"), out var b));
        Assert.Null(b);
        Assert.True(EnvelopeParser.TryOpen(Encoding.UTF8.GetBytes("{}"), out var c));
        c!.Dispose();
    }

    [Fact]
    public void Gateway_must_match_the_topic()
    {
        Assert.Equal(EnvelopeOutcome.GatewayMismatch, Parse("""{"v":"1.0","gw":2,"boot":1,"seq":1,"ts":1}""", 1, out _));
    }
}
