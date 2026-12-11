namespace Svara.Admin.Tests.Domain;

/// <summary>
/// Covers the four-eyes rule agreed with the product owner: since both admin accounts currently
/// belong to the same person, self-approval must be blocked in the domain itself, not just the UI.
/// </summary>
public class DualControlRequestTests
{
    private static readonly Guid Requester = Guid.NewGuid();
    private static readonly Guid Approver  = Guid.NewGuid();

    [Fact]
    public void Approve_BySameAdminWhoRequestedIt_Throws()
    {
        var request = CreateRequest();

        var act = () => request.Approve(Requester, DateTimeOffset.UtcNow);

        act.Should().Throw<InvalidOperationException>();
        request.Status.Should().Be(DualControlStatus.Pending);
    }

    [Fact]
    public void Approve_ByADifferentAdmin_Succeeds()
    {
        var request = CreateRequest();
        var now = DateTimeOffset.UtcNow;

        request.Approve(Approver, now);

        request.Status.Should().Be(DualControlStatus.Approved);
        request.ResolvedByAdminUserId.Should().Be(Approver);
        request.ResolvedAt.Should().Be(now);
    }

    [Fact]
    public void Approve_ARequestAlreadyResolved_Throws()
    {
        var request = CreateRequest();
        request.Approve(Approver, DateTimeOffset.UtcNow);

        var act = () => request.Approve(Approver, DateTimeOffset.UtcNow);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Approve_AfterExpiry_ThrowsAndMarksTheRequestExpired()
    {
        var request = CreateRequest(validFor: TimeSpan.FromHours(1));
        var afterExpiry = DateTimeOffset.UtcNow.AddHours(2);

        var act = () => request.Approve(Approver, afterExpiry);

        act.Should().Throw<InvalidOperationException>();
        request.Status.Should().Be(DualControlStatus.Expired);
    }

    [Fact]
    public void Reject_RecordsTheApproverAndNote()
    {
        var request = CreateRequest();
        var now = DateTimeOffset.UtcNow;

        request.Reject(Approver, "Изглежда подозрително", now);

        request.Status.Should().Be(DualControlStatus.Rejected);
        request.ResolvedByAdminUserId.Should().Be(Approver);
        request.ResolutionNote.Should().Be("Изглежда подозрително");
    }

    private static DualControlRequest CreateRequest(TimeSpan? validFor = null) =>
        DualControlRequest.Create(
            Requester,
            SensitiveActionType.AdjustChipsAboveThreshold,
            payloadJson: """{"userId":"u1","delta":100000}""",
            reason: "Компенсация за грешка в системата",
            validFor ?? TimeSpan.FromHours(24));
}
