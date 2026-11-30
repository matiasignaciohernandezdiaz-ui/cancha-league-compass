using CanchaPro.Application;
using CanchaPro.Application.Users;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

/// <summary>/users (users.manage), /users/referees (match.schedule) y /me/profile (sesión).</summary>
public static class UsersEndpoints
{
    public static RouteGroupBuilder MapUsers(this RouteGroupBuilder group)
    {
        var users = group.MapGroup("/users").RequireAuthorization();

        users.MapGet("/", async (int? page, int? pageSize, string? q, string? role, bool? active, IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (!QueryValues.TryEnum<Role>(http, role, out var r)) return QueryValues.Invalid("role", "Rol no válido.");
            return (await s.ListAsync(new UserQuery(page ?? 1, pageSize ?? 20, q, r, active), user.Actor, EndpointResults.Context(http), ct)).ToHttp(http);
        });

        users.MapGet("/referees", async (IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.RefereesAsync(user.Actor, EndpointResults.Context(http), ct)).ToHttp(http));

        users.MapPost("/", async (UserRequest body, IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/users/{d.Id}", d => d.Version));

        users.MapPut("/{userId:guid}", async (Guid userId, UserRequest body, IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(userId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version));

        users.MapPatch("/{userId:guid}/active", async (Guid userId, UserActiveRequest body, IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.SetActiveAsync(userId, body.Active, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version));

        // Foto de perfil: dato personal, solo con sesión; "private": no se guarda en cachés compartidas.
        users.MapGet("/{userId:guid}/photo", async (Guid userId, IUserService s, HttpContext http, CancellationToken ct) =>
            EndpointResults.Image(http, await s.GetPhotoAsync(userId, ct), "private, max-age=3600"));

        // El enlace con el token se devuelve solo aquí, una vez; nunca se puede volver a consultar.
        users.MapPost("/{userId:guid}/invitation", async (Guid userId, Application.Auth.IInvitationService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.IssueAsync(userId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http));

        users.MapDelete("/{userId:guid}/invitation", async (Guid userId, Application.Auth.IInvitationService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.RevokeAsync(userId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http));

        group.MapPut("/me/profile", async (ProfileRequest body, IUserService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateProfileAsync(body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        return group;
    }
}
