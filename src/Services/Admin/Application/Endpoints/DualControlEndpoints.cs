using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Application.Endpoints;

internal static class DualControlEndpoints
{
    internal const string StepUpHeaderName = "X-Step-Up-Token";

    internal static WebApplication MapDualControl(this WebApplication app)
    {
        var group = app.MapGroup("/dual-control").RequireAuthorization("AdminSession");

        group.MapPost("/requests", Create);
        group.MapGet("/requests/pending", ListPending);
        group.MapPost("/requests/{id:guid}/approve", Approve);
        group.MapPost("/requests/{id:guid}/reject", Reject);

        return app;
    }

    private static async Task<IResult> Create(
        CreateDualControlRequestBody body, HttpContext http, IDualControlService service, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        return Results.Ok(await service.RequestAsync(adminId, body, ct));
    }

    private static async Task<IResult> ListPending(IDualControlService service, CancellationToken ct) =>
        Results.Ok(await service.ListPendingAsync(ct));

    private static async Task<IResult> Approve(
        Guid id, HttpContext http, IDualControlService service, IJwtTokenService tokens, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        // Four-eyes + fresh-auth: approving a sensitive action requires the approver to have just
        // re-entered their password (see CLAUDE.md dual-control policy), proven by a valid step-up
        // token issued moments ago via POST /auth/reauth, separate from the long-lived session token.
        var stepUpToken = http.Request.Headers[StepUpHeaderName].ToString();
        var stepUp = tokens.Validate(stepUpToken);
        if (stepUp is not { Purpose: AdminTokenPurpose.StepUp } valid || valid.AdminUserId != adminId)
            return Results.Problem("Изисква се потвърждение с парола (re-auth) преди одобрение.", statusCode: StatusCodes.Status403Forbidden);

        try
        {
            return Results.Ok(await service.ApproveAsync(id, adminId, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static async Task<IResult> Reject(
        Guid id, ResolveDualControlRequestBody body, HttpContext http, IDualControlService service, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        try
        {
            return Results.Ok(await service.RejectAsync(id, adminId, body.Note, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
