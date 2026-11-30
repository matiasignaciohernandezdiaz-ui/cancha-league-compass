using CanchaPro.Api.Endpoints;
using CanchaPro.Api.Infrastructure;
using CanchaPro.Application.Auth;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CanchaPro.Api.Auth;

/// <summary>
/// Endpoints de sesión: POST /auth/login, /auth/refresh, /auth/logout y GET /auth/me.
/// Refresh token en cookie HttpOnly (solo en /api/v1/auth); token anti-CSRF en cookie legible por el
/// cliente, que lo reenvía en la cabecera X-CSRF-TOKEN (doble envío ligado a la sesión).
/// </summary>
public static class AuthEndpoints
{
    public const string RefreshCookie = "__Secure-canchapro_rt";
    public const string CsrfCookie = "canchapro_csrf";
    public const string CsrfHeader = "X-CSRF-TOKEN";
    private const string RefreshPath = "/api/v1/auth";

    public static RouteGroupBuilder MapAuth(this RouteGroupBuilder group)
    {
        var auth = group.MapGroup("/auth");

        auth.MapPost("/login", async Task<Results<Ok<SessionResponse>, ProblemHttpResult, ValidationProblem>> (
            LoginRequest body, IAuthService service, HttpContext http, CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(body.Email)) errors["email"] = ["El correo es obligatorio."];
            if (string.IsNullOrEmpty(body.Password)) errors["password"] = ["La contraseña es obligatoria."];
            if (errors.Count > 0) return TypedResults.ValidationProblem(errors, title: "Datos inválidos");

            var result = await service.LoginAsync(body, EndpointResults.Context(http), ct);
            if (result.Session is null) return InvalidCredentials();
            WriteSessionCookies(http, result.Session);
            return TypedResults.Ok(result.Session.Response);
        }).RequireRateLimiting(SecurityExtensions.AuthPolicy).AllowAnonymous();

        auth.MapPost("/refresh", async Task<Results<Ok<SessionResponse>, ProblemHttpResult>> (
            IAuthService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.RefreshAsync(
                http.Request.Cookies[RefreshCookie], http.Request.Headers[CsrfHeader].ToString(), EndpointResults.Context(http), ct);
            if (result.Session is null)
            {
                if (result.Failure != AuthFailure.CsrfMismatch) ClearSessionCookies(http);
                return SessionProblem(result.Failure);
            }
            WriteSessionCookies(http, result.Session);
            return TypedResults.Ok(result.Session.Response);
        }).RequireRateLimiting(SecurityExtensions.AuthPolicy).AllowAnonymous();

        // Funciona aunque el access token haya vencido: se identifica la sesión por la cookie + CSRF.
        auth.MapPost("/logout", async Task<Results<NoContent, ProblemHttpResult>> (
            IAuthService service, HttpContext http, CancellationToken ct) =>
        {
            var failure = await service.LogoutAsync(
                http.Request.Cookies[RefreshCookie], http.Request.Headers[CsrfHeader].ToString(), EndpointResults.Context(http), ct);
            if (failure is not null) return SessionProblem(failure);
            ClearSessionCookies(http);
            return TypedResults.NoContent();
        }).AllowAnonymous();

        auth.MapGet("/me", async Task<Results<Ok<UserDto>, NotFound>> (
            IAuthService service, HttpContext http, CancellationToken ct) =>
        {
            var id = Guid.Parse(http.User.Identity!.Name!);
            var user = await service.GetUserAsync(id, ct);
            return user is null ? TypedResults.NotFound() : TypedResults.Ok(user);
        }).RequireAuthorization();

        // Invitaciones: públicas, con el límite estricto de autenticación. El token llega en el cuerpo (la pantalla
        // lo toma del fragmento del enlace), nunca en la URL, para que no quede en logs, historial ni Referer.
        auth.MapPost("/invitations/inspect", async (InvitationTokenRequest body, IInvitationService service, HttpContext http, CancellationToken ct) =>
            (await service.InspectAsync(body.Token, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireRateLimiting(SecurityExtensions.AuthPolicy).AllowAnonymous();

        auth.MapPost("/invitations/accept", async (InvitationAcceptRequest body, IInvitationService service, HttpContext http, CancellationToken ct) =>
            (await service.AcceptAsync(body, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireRateLimiting(SecurityExtensions.AuthPolicy).AllowAnonymous();

        return group;
    }

    /// <summary>Mismo mensaje para usuario inexistente, contraseña errónea, inactivo o bloqueado (anti enumeración).</summary>
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(title: "Correo o contraseña incorrectos.", statusCode: StatusCodes.Status401Unauthorized);

    private static ProblemHttpResult SessionProblem(AuthFailure? failure) => failure == AuthFailure.CsrfMismatch
        ? TypedResults.Problem(title: "Solicitud no válida (CSRF).", statusCode: StatusCodes.Status403Forbidden)
        : TypedResults.Problem(title: "Tu sesión expiró. Vuelve a ingresar.", statusCode: StatusCodes.Status401Unauthorized);

    private static void WriteSessionCookies(HttpContext http, SessionIssued s)
    {
        var expires = s.RefreshExpiresAt;
        http.Response.Cookies.Append(RefreshCookie, s.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshPath, // el navegador solo la envía a /api/v1/auth/*
            Expires = expires,
            IsEssential = true,
        });
        http.Response.Cookies.Append(CsrfCookie, s.CsrfToken, new CookieOptions
        {
            HttpOnly = false, // el frontend la lee y la reenvía en X-CSRF-TOKEN
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = expires,
            IsEssential = true,
        });
    }

    private static void ClearSessionCookies(HttpContext http)
    {
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = RefreshPath, Secure = true, SameSite = SameSiteMode.Strict });
        http.Response.Cookies.Delete(CsrfCookie, new CookieOptions { Path = "/", Secure = true, SameSite = SameSiteMode.Strict });
    }
}
