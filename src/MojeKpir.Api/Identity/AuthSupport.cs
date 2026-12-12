using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Identity;

public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, string RefreshToken, Guid SessionId);

internal static class AuthSupport
{
    public static TokenResponse ToResponse(this TokenPair pair, TimeProvider time) => new(
        pair.AccessToken,
        "Bearer",
        (int)Math.Max(0, (pair.AccessTokenExpiresAt - time.GetUtcNow()).TotalSeconds),
        pair.RefreshToken,
        pair.SessionId);

    public static IResult ToTokenResult(this Result<TokenPair> result, TimeProvider time, HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        return result.ToHttpResult(pair => Results.Ok(pair.ToResponse(time)));
    }

    public static IResult ToLoginResult(this Result<MojeKpir.Application.Identity.Authentication.LoginOutcome> result, TimeProvider time, HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        return result.ToHttpResult(outcome => outcome.Tokens is { } pair
            ? Results.Ok(pair.ToResponse(time))
            : Results.Ok(new { mfaRequired = true, mfaToken = outcome.MfaToken }));
    }

    public static IResult TooManyRequests() => new Tlumaczenia.LocalizedProblem(
        new Domain.SharedKernel.Results.Error("rate_limit.exceeded", "Zbyt wiele prób. Spróbuj ponownie później.", Domain.SharedKernel.Results.ErrorType.BusinessRule),
        StatusCodes.Status429TooManyRequests);

    /// <summary>Odpowiedź 202 identyczna niezależnie od istnienia konta (anty-enumeracja).</summary>
    public static IResult Accepted(this Result result) =>
        result.IsSuccess ? Results.StatusCode(StatusCodes.Status202Accepted) : result.Error.ToProblem();
}
