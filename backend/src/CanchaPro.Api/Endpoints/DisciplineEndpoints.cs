using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Discipline;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

/// <summary>/sanctions (público, sin borradores) y /fines (privado: fines.view).</summary>
public static class DisciplineEndpoints
{
    public static RouteGroupBuilder MapDiscipline(this RouteGroupBuilder group)
    {
        var sanctions = group.MapGroup("/sanctions");

        sanctions.MapGet("/", async (int? page, int? pageSize, Guid? tournamentId, Guid? seasonId, Guid? playerId, IDisciplineService s, CancellationToken ct) =>
            Results.Ok(await s.ListSanctionsAsync(new SanctionQuery(page ?? 1, pageSize ?? 20, tournamentId, seasonId, playerId), ct))).AllowAnonymous();

        sanctions.MapPost("/", async (SanctionRequest body, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateSanctionAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/sanctions/{d.Id}", d => d.Version)).RequireAuthorization();

        // Id de texto: GUID (manual) o "auto-…" (automática, inmutable ⇒ 422).
        sanctions.MapPut("/{sanctionId:maxlength(64)}", async (string sanctionId, SanctionRequest body, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateSanctionAsync(sanctionId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        sanctions.MapDelete("/{sanctionId:maxlength(64)}", async (string sanctionId, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteSanctionAsync(sanctionId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        var fines = group.MapGroup("/fines");

        fines.MapGet("/", async (int? page, int? pageSize, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.ListFinesAsync(new PageQuery(page ?? 1, pageSize ?? 20), user.Actor, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireAuthorization();

        fines.MapPost("/", async (FineRequest body, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateFineAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/fines/{d.Id}", d => d.Version)).RequireAuthorization();

        fines.MapPut("/{fineId:guid}", async (Guid fineId, FineRequest body, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateFineAsync(fineId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        fines.MapPatch("/{fineId:guid}/status", async (Guid fineId, StatusChangeRequest<FineStatus> body, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.ChangeFineStatusAsync(fineId, body.Status, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        fines.MapDelete("/{fineId:guid}", async (Guid fineId, IDisciplineService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteFineAsync(fineId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        return group;
    }
}
