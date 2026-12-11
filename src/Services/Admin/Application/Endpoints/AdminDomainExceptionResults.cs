using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Application.Endpoints;

/// <summary>
/// Maps domain exceptions to the HTTP status they represent. <see cref="SvaraExceptionHandling"/>
/// only masks 5xx bodies, so these specific, user-facing Bulgarian messages reach the client as-is.
/// </summary>
internal static class AdminDomainExceptionResults
{
    public static IResult ToProblem(this AdminDomainException ex)
    {
        var status = ex switch
        {
            InvalidCredentialsException      => StatusCodes.Status401Unauthorized,
            InvalidTotpCodeException         => StatusCodes.Status401Unauthorized,
            InvalidBackupCodeException       => StatusCodes.Status401Unauthorized,
            InvalidPendingTokenException     => StatusCodes.Status401Unauthorized,
            TotpLockedException              => StatusCodes.Status429TooManyRequests,
            TotpAlreadyEnabledException      => StatusCodes.Status409Conflict,
            DualControlRequestNotFoundException => StatusCodes.Status404NotFound,
            BotTableNotFoundException        => StatusCodes.Status404NotFound,
            _                                 => StatusCodes.Status400BadRequest,
        };

        return Results.Problem(detail: ex.Message, statusCode: status);
    }
}
