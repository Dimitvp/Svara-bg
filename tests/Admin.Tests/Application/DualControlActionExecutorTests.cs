using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Application.Services;

namespace Svara.Admin.Tests.Application;

public class DualControlActionExecutorTests
{
    private readonly IIdentityAdminClient _identity = Substitute.For<IIdentityAdminClient>();
    private readonly IAdminUserRepository _adminUsers = Substitute.For<IAdminUserRepository>();

    private DualControlActionExecutor CreateExecutor() => new(_identity, _adminUsers);

    [Fact]
    public async Task ExecuteAsync_BanUser_CallsIdentityWithDeserializedPayloadAndReason()
    {
        _identity.BanUserAsync("player-1", 7, "Измама", Arg.Any<CancellationToken>())
            .Returns(PlayerActionResult.Success);

        var payload = System.Text.Json.JsonSerializer.Serialize(new BanUserPayload("player-1", 7));
        await CreateExecutor().ExecuteAsync(SensitiveActionType.BanUser, payload, "Измама", default);

        await _identity.Received(1).BanUserAsync("player-1", 7, "Измама", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UnbanUser_CallsIdentityWithReason()
    {
        _identity.UnbanUserAsync("player-2", "Обжалване прието", Arg.Any<CancellationToken>())
            .Returns(PlayerActionResult.Success);

        var payload = System.Text.Json.JsonSerializer.Serialize(new UnbanUserPayload("player-2"));
        await CreateExecutor().ExecuteAsync(SensitiveActionType.UnbanUser, payload, "Обжалване прието", default);

        await _identity.Received(1).UnbanUserAsync("player-2", "Обжалване прието", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_AdjustChipsAboveThreshold_CallsIdentityWithDeltaAndReason()
    {
        _identity.AdjustChipsAsync("player-3", 100_000m, "Компенсация", Arg.Any<CancellationToken>())
            .Returns(PlayerActionResult.Success);

        var payload = System.Text.Json.JsonSerializer.Serialize(new AdjustChipsPayload("player-3", 100_000m));
        await CreateExecutor().ExecuteAsync(SensitiveActionType.AdjustChipsAboveThreshold, payload, "Компенсация", default);

        await _identity.Received(1).AdjustChipsAsync("player-3", 100_000m, "Компенсация", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_IdentityReportsNotFound_ThrowsSoApprovalIsNotPersisted()
    {
        _identity.BanUserAsync("missing-player", null, "test", Arg.Any<CancellationToken>())
            .Returns(PlayerActionResult.NotFound);

        var payload = System.Text.Json.JsonSerializer.Serialize(new BanUserPayload("missing-player", null));
        var act = () => CreateExecutor().ExecuteAsync(SensitiveActionType.BanUser, payload, "test", default);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ExecuteAsync_ChangeAdminRole_IsANoOp_NoRealOperationExistsYet()
    {
        var act = () => CreateExecutor().ExecuteAsync(SensitiveActionType.ChangeAdminRole, "{}", "test", default);

        await act.Should().NotThrowAsync();
        await _identity.DidNotReceiveWithAnyArgs().BanUserAsync(default!, default, default!, default);
    }

    [Fact]
    public async Task ExecuteAsync_ResetAdminTotp_ClearsTargetsTotpEnrollment()
    {
        var target = EnrolledTarget();
        _adminUsers.FindByIdAsync(target.Id, Arg.Any<CancellationToken>()).Returns(target);

        var payload = System.Text.Json.JsonSerializer.Serialize(new ResetAdminTotpPayload(target.Id));
        await CreateExecutor().ExecuteAsync(SensitiveActionType.ResetAdminTotp, payload, "Изгуби телефона си", default);

        target.TotpEnabled.Should().BeFalse();
        await _adminUsers.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ResetAdminTotp_TargetNoLongerExists_ThrowsSoApprovalIsNotPersisted()
    {
        _adminUsers.FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((AdminUser?)null);

        var payload = System.Text.Json.JsonSerializer.Serialize(new ResetAdminTotpPayload(Guid.NewGuid()));
        var act = () => CreateExecutor().ExecuteAsync(SensitiveActionType.ResetAdminTotp, payload, "test", default);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static AdminUser EnrolledTarget()
    {
        var user = AdminUser.Create("locked-out@svara.bg", "Admin 2", "hash");
        user.BeginTotpEnrollment("encrypted-secret");
        var generator = Substitute.For<ITotpCodeGenerator>();
        generator.GenerateCode(Arg.Any<byte[]>(), Arg.Any<long>()).Returns("123456");
        user.ConfirmTotpEnrollment("123456", [1, 2, 3, 4], 0, generator).Should().BeTrue();
        return user;
    }
}
