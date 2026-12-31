using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using BackendV2.Tests.Support;
using WireProtocol.Usms;

namespace BackendV2.Tests.Provisioning;

/// <summary>Quy tắc thuần của danh sách đã duyệt (Phụ lục A Mục 6, 7).</summary>
public class NodeRegistryTests
{
    [Theory]
    [InlineData("PI-00A1B2", true)]
    [InlineData("a:b.c_d-1", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("PI 1", false)]
    [InlineData("PI-1\n", false)]
    [InlineData("<script>", false)]
    public void Hardware_id_only_allows_safe_characters(string? uid, bool expected) =>
        Assert.Equal(expected, NodeRegistry.IsValidUid(uid));

    [Fact]
    public void Hardware_id_is_at_most_64_characters()
    {
        Assert.True(NodeRegistry.IsValidUid(new string('A', 64)));
        Assert.False(NodeRegistry.IsValidUid(new string('A', 65)));
    }

    [Theory]
    [InlineData(RegistrationDecision.None, "NH-1", true)]
    [InlineData(RegistrationDecision.Revoked, "NH-1", true)]
    [InlineData(RegistrationDecision.Rejected, "NH-2", false)]
    [InlineData(RegistrationDecision.Approved, "NH-1", false)]
    [InlineData(RegistrationDecision.Approved, null, false)]
    [InlineData(RegistrationDecision.Approved, "NH-2", true)]
    public void Request_needs_a_decision_only_when_the_current_one_does_not_cover_it(
        RegistrationDecision decision, string? requested, bool expected) =>
        Assert.Equal(expected, NodeRegistry.NeedsDecision(new NodeRegistration { Decision = decision, NhUid = "NH-1" }, requested));

    [Theory]
    [InlineData(4, null, 5)]
    [InlineData(4, 4L, 5)]
    [InlineData(4, 20L, 21)]
    public void Next_revision_exceeds_everything_known(long rev, long? reported, long expected) =>
        Assert.Equal(expected, NodeRegistry.NextRevision(new LineRegistry { Rev = rev, ReportedRev = reported }));

    [Theory]
    [InlineData(null, 9, 9L, DecisionLevel.Saved)]
    [InlineData(5L, 4, null, DecisionLevel.Saved)]
    [InlineData(5L, 5, null, DecisionLevel.Sent)]
    [InlineData(5L, 6, 4L, DecisionLevel.Sent)]
    [InlineData(5L, 5, 5L, DecisionLevel.Applied)]
    [InlineData(5L, 7, 6L, DecisionLevel.Applied)]
    public void Decision_level_follows_what_was_sent_and_what_the_gateway_reports(
        long? decisionRev, long sent, long? reported, DecisionLevel expected) =>
        Assert.Equal(expected, NodeRegistry.LevelOf(
            new NodeRegistration { DecisionRev = decisionRev }, new LineRegistry { SentRev = sent, ReportedRev = reported }));

    [Fact]
    public void Message_lists_every_decision_and_leaves_out_undecided_devices()
    {
        var message = NodeRegistry.BuildMessage(7,
        [
            new() { PiUid = "PI-C", Decision = RegistrationDecision.Revoked, NodeByteId = 2 },
            new() { PiUid = "PI-A", Decision = RegistrationDecision.Approved, NodeByteId = 1, NhUid = "NH-A" },
            new() { PiUid = "PI-D", Decision = RegistrationDecision.None },
            new() { PiUid = "PI-B", Decision = RegistrationDecision.Rejected }
        ], GatewayTestHost.T0);

        Assert.Equal(7, message.Revision);
        Assert.Equal(
        [
            ("PI-B", (ushort)0, UsmsRegistryStates.Rejected), ("PI-A", (ushort)1, UsmsRegistryStates.Approved),
            ("PI-C", (ushort)2, UsmsRegistryStates.Revoked)
        ], message.Items.Select(i => (i.PiUid, i.Node, i.State)));
        Assert.Equal("NH-A", message.Items[1].NhUid);
    }
}
