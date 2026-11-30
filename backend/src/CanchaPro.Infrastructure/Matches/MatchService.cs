using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Matches;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Matches;

/// <summary>
/// Partidos. Lectura pública salvo los de torneos en borrador (404 sin tournament.viewDraft).
/// Programar/reprogramar/eliminar: match.schedule. Estado, eventos, observaciones y penales: match.operate
/// (el árbitro solo en su partido asignado). Convocatoria: match.squad (el delegado solo en el lado de su equipo).
/// Cada escritura se hace en una transacción que actualiza la rowversion del partido: dos operaciones
/// simultáneas sobre el mismo partido (p. ej. un evento y la finalización) no pueden aplicarse ambas.
/// </summary>
internal sealed class MatchService(CanchaProDbContext db, IClock clock, AccessDenials denials) : IMatchService
{
    private const string ReadOnlyTournament = "El torneo está finalizado o archivado: sus partidos son de solo lectura.";
    private const string Concurrent = "El partido fue modificado por otra persona. Recarga e intenta de nuevo.";

    public async Task<PagedResult<MatchDto>> ListAsync(MatchQuery query, Actor actor, CancellationToken ct)
    {
        var q = db.Matches.AsNoTracking().Include(m => m.Tournament).AsQueryable();
        if (!Authorization.Can(actor, PermissionAction.TournamentViewDraft)) q = q.Where(m => m.Tournament!.Status != TournamentStatus.Borrador);
        if (query.TournamentId is { } t) q = q.Where(m => m.TournamentId == t);
        if (query.SeasonId is { } s) q = q.Where(m => m.Tournament!.SeasonId == s);
        if (query.TeamId is { } team) q = q.Where(m => m.HomeId == team || m.AwayId == team);
        if (query.Status is { } st) q = q.Where(m => m.Status == st);
        if (query.View is { } v && MatchRules.Views[v] is { } statuses) q = q.Where(m => statuses.Contains(m.Status));
        if (query.From is { } from) q = q.Where(m => m.Date >= from);
        if (query.To is { } to) q = q.Where(m => m.Date <= to);
        var list = await q.ToListAsync(ct);

        var term = Text.Normalize(query.Q is { Length: > MatchRules.QueryMax } x ? x[..MatchRules.QueryMax] : query.Q);
        if (term.Length > 0)
        {
            var names = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
            list = list.Where(m => Text.Normalize($"{names.GetValueOrDefault(m.HomeId)} {names.GetValueOrDefault(m.AwayId)} {m.Venue}")
                .Contains(term, StringComparison.Ordinal)).ToList();
        }
        var ascending = query.Sort == "date" || (query.Sort is null && query.View == "proximos");
        var sorted = ascending
            ? list.OrderBy(m => m.Date).ThenBy(m => m.Time).ThenBy(m => m.Id)
            : list.OrderByDescending(m => m.Date).ThenByDescending(m => m.Time).ThenByDescending(m => m.Id);
        var page = query.SafePage;
        var size = query.SafePageSize;
        var items = sorted.Skip((page - 1) * size).Take(size).ToList();
        return new PagedResult<MatchDto>(await ToDtosAsync(items, actor, ct), page, size, list.Count);
    }

    public async Task<MatchDto?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var m = await db.Matches.AsNoTracking().Include(x => x.Tournament).FirstOrDefaultAsync(x => x.Id == id, ct);
        return m is not null && Visible(actor, m) ? (await ToDtosAsync([m], actor, ct))[0] : null;
    }

    public async Task<IReadOnlyList<MatchEventDto>?> EventsAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var m = await db.Matches.AsNoTracking().Include(x => x.Tournament).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null || !Visible(actor, m)) return null;
        return (await db.MatchEvents.AsNoTracking().Where(e => e.MatchId == id).ToListAsync(ct))
            .OrderBy(e => e.Minute).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id).Select(MatchReadModel.ToDto).ToList();
    }

    // Programación

    public async Task<OperationResult<MatchDto>> CreateAsync(MatchRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.MatchSchedule))
            return await denials.DenyAsync<MatchDto>(actor, PermissionAction.MatchSchedule, "match", null, ctx, ct);
        var tournament = await LoadTournamentAsync(request.TournamentId, ct);
        if (tournament is not null && IsReadOnly(tournament)) return OperationResult<MatchDto>.Rule(ReadOnlyTournament);
        var (errors, time) = await ValidateScheduleAsync(request, tournament, null, ct);
        if (errors.Any) return OperationResult<MatchDto>.Invalid(errors.Items);

        return await InTransactionAsync(async () =>
        {
            var m = new Match { Status = MatchStatus.Programado };
            Apply(m, request, time);
            m.BracketSlot = await SlotAsync(m, null, ct);
            db.Matches.Add(m);
            Touch(tournament!);
            db.Audit(clock, actor.UserId, "match.create", ctx.IpAddress, m.Id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Created(await DtoAsync(m, actor, ct));
        }, ct);
    }

    public async Task<OperationResult<MatchDto>> UpdateAsync(Guid id, MatchRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.MatchSchedule))
            return await denials.DenyAsync<MatchDto>(actor, PermissionAction.MatchSchedule, "match", id, ctx, ct);
        var m = await LoadAsync(id, ct);
        if (m is null) return OperationResult<MatchDto>.NotFound();
        if (IsReadOnly(m.Tournament!)) return OperationResult<MatchDto>.Rule(ReadOnlyTournament);
        if (m.Status is not (MatchStatus.Programado or MatchStatus.Suspendido))
            return OperationResult<MatchDto>.Rule("Solo se reprograman partidos programados o suspendidos.");
        if (!db.ApplyIfMatch(m, ifMatch)) return OperationResult<MatchDto>.Conflict(Concurrent);

        var tournament = request.TournamentId == m.TournamentId ? m.Tournament : await LoadTournamentAsync(request.TournamentId, ct);
        if (tournament is not null && IsReadOnly(tournament)) return OperationResult<MatchDto>.Rule(ReadOnlyTournament);
        var (errors, time) = await ValidateScheduleAsync(request, tournament, id, ct);
        var teamsChanged = request.HomeId != m.HomeId || request.AwayId != m.AwayId;
        if (!errors.Any && teamsChanged && await db.MatchEvents.AnyAsync(e => e.MatchId == id, ct))
            errors.Add("homeId", "El partido ya tiene eventos.");
        if (errors.Any) return OperationResult<MatchDto>.Invalid(errors.Items);

        return await InTransactionAsync(async () =>
        {
            // Cambiar un equipo invalida la convocatoria de ese lado.
            m.Squads.RemoveAll(s => (s.Side == MatchSide.Home && request.HomeId != m.HomeId) || (s.Side == MatchSide.Away && request.AwayId != m.AwayId));
            var previous = (m.TournamentId, m.Stage, m.Round);
            Apply(m, request, time);
            m.BracketSlot = await SlotAsync(m, previous == (m.TournamentId, m.Stage, m.Round) ? m.BracketSlot : null, ct);
            Touch(m);
            Touch(tournament!);
            db.Audit(clock, actor.UserId, "match.update", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    /// <summary>
    /// Un partido con historial (iniciado, jugado o con eventos) no se elimina (409). Sin historial solo
    /// quedan programados, cancelados o suspendidos; tampoco si la ronda eliminatoria siguiente ya existe.
    /// </summary>
    public async Task<OperationResult<MatchDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.MatchSchedule))
            return await denials.DenyAsync<MatchDto>(actor, PermissionAction.MatchSchedule, "match", id, ctx, ct);
        var m = await LoadAsync(id, ct);
        if (m is null) return OperationResult<MatchDto>.NotFound();
        if (IsReadOnly(m.Tournament!)) return OperationResult<MatchDto>.Rule(ReadOnlyTournament);

        return await InTransactionAsync(async () =>
        {
            if (MatchRules.Started.Contains(m.Status) || await db.MatchEvents.AnyAsync(e => e.MatchId == id, ct))
                return OperationResult<MatchDto>.Conflict("Tiene historial (partido iniciado o con eventos): no se puede eliminar.");
            if (await LaterKnockoutRoundExistsAsync(m, ct))
                return OperationResult<MatchDto>.Conflict("Ya existe la ronda siguiente que depende de este partido.");
            Touch(m.Tournament!);
            db.Matches.Remove(m);
            db.Audit(clock, actor.UserId, "match.delete", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.NoContent();
        }, ct);
    }

    // Operación del partido

    public async Task<OperationResult<MatchDto>> ChangeStatusAsync(Guid id, MatchStatus? target, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var (m, denied) = await LoadForOperationAsync(id, actor, ctx, ct);
        if (denied is not null) return denied;
        if (target is not { } to) return OperationResult<MatchDto>.Invalid(new ValidationErrors().Add("status", "Indica el estado.").Items);
        if (!db.ApplyIfMatch(m!, ifMatch)) return OperationResult<MatchDto>.Conflict(Concurrent);

        return await InTransactionAsync(async () =>
        {
            var error = await TransitionErrorAsync(m!, to, ct);
            if (error is not null) return OperationResult<MatchDto>.Rule(error);
            var from = m!.Status;
            m.Status = to;
            Touch(m);
            db.Audit(clock, actor.UserId, "match.status", ctx.IpAddress, $"{id} {from}->{to}");
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    private async Task<string?> TransitionErrorAsync(Match m, MatchStatus to, CancellationToken ct)
    {
        if (!MatchRules.NextStatuses[m.Status].Contains(to)) return "Ese cambio de estado no está permitido.";
        if (to is MatchStatus.EnVivo or MatchStatus.Finalizado)
        {
            if (m.Tournament!.Status != TournamentStatus.EnCurso) return "El torneo debe estar en curso.";
            if (m.Date > clock.Today) return "El partido está programado para una fecha futura.";
            if (m.Squads.Count(s => s.Side == MatchSide.Home) < MatchRules.MinSquad || m.Squads.Count(s => s.Side == MatchSide.Away) < MatchRules.MinSquad)
                return $"Cada equipo necesita al menos {MatchRules.MinSquad} convocados.";
        }
        if (to == MatchStatus.Finalizado && m.Stage == MatchStage.Eliminatoria)
        {
            var score = await ScoreAsync(m, ct);
            if (score.Home == score.Away)
            {
                if (m.HomePenalties is null || m.AwayPenalties is null) return "Partido eliminatorio empatado: registra el resultado de los penales.";
                if (m.HomePenalties == m.AwayPenalties) return "Los penales no pueden terminar empatados.";
            }
        }
        if (m.Status == MatchStatus.Finalizado && to == MatchStatus.EnVivo && await LaterKnockoutRoundExistsAsync(m, ct))
            return "No se puede reabrir: ya se generó la ronda siguiente.";
        return null;
    }

    public async Task<OperationResult<MatchDto>> SetSquadAsync(Guid id, SquadRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var m = await LoadAsync(id, ct);
        if (m is null || !Visible(actor, m)) return OperationResult<MatchDto>.NotFound();
        if (request.Side is not { } side) return OperationResult<MatchDto>.Invalid(new ValidationErrors().Add("side", "Indica el lado (home o away).").Items);
        var teamId = side == MatchSide.Home ? m.HomeId : m.AwayId;
        if (!Authorization.Can(actor, PermissionAction.MatchSquad, new PermissionContext(TeamId: teamId, MatchRefereeId: m.RefereeId)))
            return await denials.DenyAsync<MatchDto>(actor, PermissionAction.MatchSquad, "match", id, ctx, ct);
        if (IsReadOnly(m.Tournament!)) return OperationResult<MatchDto>.Rule(ReadOnlyTournament);
        if (request.PlayerIds is null) return OperationResult<MatchDto>.Invalid(new ValidationErrors().Add("playerIds", "Indica los jugadores convocados.").Items);
        if (m.Status is MatchStatus.Finalizado or MatchStatus.Cancelado)
            return OperationResult<MatchDto>.Rule("La convocatoria no se puede modificar en un partido finalizado o cancelado.");

        var ids = request.PlayerIds.Distinct().ToList();
        var current = m.Squads.Where(s => s.Side == side).Select(s => s.PlayerId).ToHashSet();
        var players = await db.Players.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var pid in ids)
        {
            if (!players.TryGetValue(pid, out var p) || p.TeamId != teamId) return OperationResult<MatchDto>.Rule("Solo se pueden convocar jugadores del propio equipo.");
            if (p.Status == PlayerStatus.Suspendido && !current.Contains(pid)) return OperationResult<MatchDto>.Rule($"{p.FirstName} {p.LastName} está suspendido.");
        }
        var removed = current.Where(pid => !ids.Contains(pid)).ToList();
        if (removed.Count > 0 && await db.MatchEvents.AnyAsync(e => e.MatchId == id &&
                (removed.Contains(e.PlayerId) || (e.AssistPlayerId != null && removed.Contains(e.AssistPlayerId.Value)) ||
                 (e.PlayerInId != null && removed.Contains(e.PlayerInId.Value))), ct))
            return OperationResult<MatchDto>.Rule("No se puede quitar a un jugador que ya tiene eventos en este partido.");

        return await InTransactionAsync(async () =>
        {
            m.Squads.RemoveAll(s => s.Side == side && !ids.Contains(s.PlayerId));
            foreach (var pid in ids.Where(pid => !current.Contains(pid)))
                m.Squads.Add(new MatchSquadEntry { MatchId = id, PlayerId = pid, Side = side });
            Touch(m);
            db.Audit(clock, actor.UserId, "match.squad", ctx.IpAddress, $"{id} {side} {ids.Count}");
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    public async Task<OperationResult<MatchEventDto>> AddEventAsync(Guid id, MatchEventRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var (m, denied) = await LoadForOperationAsync(id, actor, ctx, ct);
        if (denied is not null) return Convert<MatchEventDto>(denied);
        if (!MatchRules.EventsOpen(m!.Status)) return OperationResult<MatchEventDto>.Rule("Solo se registran eventos con el partido en juego o en descanso.");

        var previous = await db.MatchEvents.AsNoTracking().Where(e => e.MatchId == id)
            .Select(e => new { e.Type, e.Minute, e.PlayerId, e.PlayerInId }).ToListAsync(ct);
        var errors = MatchRules.ValidateEvent(request, m.HomeId, m.AwayId,
            m.Squads.Where(s => s.Side == MatchSide.Home).Select(s => s.PlayerId).ToHashSet(),
            m.Squads.Where(s => s.Side == MatchSide.Away).Select(s => s.PlayerId).ToHashSet(),
            previous.Select(e => (e.Type, e.Minute, e.PlayerId, e.PlayerInId)).ToList());
        if (errors.Any) return OperationResult<MatchEventDto>.Invalid(errors.Items);

        return await InTransactionAsync(async () =>
        {
            var e = new MatchEvent
            {
                MatchId = id, Type = request.Type!.Value, Minute = request.Minute!.Value, TeamId = request.TeamId!.Value,
                PlayerId = request.PlayerId!.Value, AssistPlayerId = request.AssistPlayerId, PlayerInId = request.PlayerInId,
                CreatedAt = clock.UtcNow,
            };
            db.MatchEvents.Add(e);
            Touch(m);
            db.Audit(clock, actor.UserId, "match.event.add", ctx.IpAddress, $"{id} {e.Id}");
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchEventDto>.Created(MatchReadModel.ToDto(e));
        }, ct);
    }

    public async Task<OperationResult<MatchDto>> RemoveEventAsync(Guid id, Guid eventId, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var (m, denied) = await LoadForOperationAsync(id, actor, ctx, ct);
        if (denied is not null) return denied;
        var e = await db.MatchEvents.FirstOrDefaultAsync(x => x.Id == eventId && x.MatchId == id, ct);
        if (e is null) return OperationResult<MatchDto>.NotFound();
        if (!MatchRules.EventsOpen(m!.Status)) return OperationResult<MatchDto>.Rule("Solo se editan eventos con el partido en juego o en descanso.");

        return await InTransactionAsync(async () =>
        {
            db.MatchEvents.Remove(e);
            Touch(m);
            db.Audit(clock, actor.UserId, "match.event.remove", ctx.IpAddress, $"{id} {eventId}");
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    public async Task<OperationResult<MatchDto>> SetNotesAsync(Guid id, string? notes, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var (m, denied) = await LoadForOperationAsync(id, actor, ctx, ct);
        if (denied is not null) return denied;
        var value = (notes ?? "").Trim();
        if (Text.Length(value) > MatchRules.NotesMax)
            return OperationResult<MatchDto>.Invalid(new ValidationErrors().Add("notes", $"Máximo {MatchRules.NotesMax} caracteres.").Items);

        return await InTransactionAsync(async () =>
        {
            m!.Notes = value;
            Touch(m);
            db.Audit(clock, actor.UserId, "match.notes", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    public async Task<OperationResult<MatchDto>> SetPenaltiesAsync(Guid id, PenaltiesRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var (m, denied) = await LoadForOperationAsync(id, actor, ctx, ct);
        if (denied is not null) return denied;
        if (m!.Stage != MatchStage.Eliminatoria) return OperationResult<MatchDto>.Rule("Solo las eliminatorias se definen por penales.");
        if (!MatchRules.EventsOpen(m.Status)) return OperationResult<MatchDto>.Rule("El partido debe estar en juego o en descanso.");
        if (request.Home is not (>= 0 and <= MatchRules.PenaltiesMax) || request.Away is not (>= 0 and <= MatchRules.PenaltiesMax))
            return OperationResult<MatchDto>.Invalid(new ValidationErrors().Add("penalties", "Indica penales válidos.").Items);
        if (request.Home == request.Away) return OperationResult<MatchDto>.Rule("Los penales no pueden terminar empatados.");

        return await InTransactionAsync(async () =>
        {
            var score = await ScoreAsync(m, ct);
            if (score.Home != score.Away) return OperationResult<MatchDto>.Rule("Los penales solo aplican si hay empate.");
            (m.HomePenalties, m.AwayPenalties) = (request.Home, request.Away);
            Touch(m);
            db.Audit(clock, actor.UserId, "match.penalties", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<MatchDto>.Ok(await DtoAsync(m, actor, ct));
        }, ct);
    }

    // Utilidades

    private static bool Visible(Actor actor, Match m) => Authorization.CanSeeTournament(actor, m.Tournament!.Status);

    private static bool IsReadOnly(Tournament t) => t.Status is TournamentStatus.Finalizado or TournamentStatus.Archivado;

    private Task<Match?> LoadAsync(Guid id, CancellationToken ct) =>
        db.Matches.Include(m => m.Tournament).Include(m => m.Squads).FirstOrDefaultAsync(m => m.Id == id, ct);

    private async Task<Tournament?> LoadTournamentAsync(Guid? id, CancellationToken ct) =>
        id is { } t ? await db.Tournaments.Include(x => x.Teams).FirstOrDefaultAsync(x => x.Id == t, ct) : null;

    /// <summary>Partido visible, permiso match.operate (árbitro: solo el asignado) y torneo escribible.</summary>
    private async Task<(Match? Match, OperationResult<MatchDto>? Denied)> LoadForOperationAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var m = await LoadAsync(id, ct);
        if (m is null || !Visible(actor, m)) return (null, OperationResult<MatchDto>.NotFound());
        if (!Authorization.Can(actor, PermissionAction.MatchOperate, new PermissionContext(MatchRefereeId: m.RefereeId)))
            return (null, await denials.DenyAsync<MatchDto>(actor, PermissionAction.MatchOperate, "match", id, ctx, ct));
        if (IsReadOnly(m.Tournament!)) return (null, OperationResult<MatchDto>.Rule(ReadOnlyTournament));
        return (m, null);
    }

    /// <summary>Reglas de programación que dependen del torneo y de los demás partidos.</summary>
    private async Task<(ValidationErrors Errors, TimeOnly Time)> ValidateScheduleAsync(MatchRequest r, Tournament? t, Guid? editingId, CancellationToken ct)
    {
        var e = MatchRules.Validate(r, out var time);
        if (t is null)
        {
            if (!e.Items.ContainsKey("tournamentId")) e.Add("tournamentId", "Selecciona un torneo.");
            return (e, time);
        }
        if (t.Status != TournamentStatus.EnCurso) e.Add("tournamentId", "Solo se programan partidos en torneos en curso.");
        var enrolled = t.Teams.Select(x => x.TeamId).ToHashSet();
        if (r.HomeId is { } h && !e.Items.ContainsKey("homeId") && !enrolled.Contains(h)) e.Add("homeId", "El equipo no está inscrito en el torneo.");
        if (r.AwayId is { } a && !e.Items.ContainsKey("awayId") && !enrolled.Contains(a)) e.Add("awayId", "El equipo no está inscrito en el torneo.");
        if (r.Stage is { } stage && !MatchRules.StagesFor[t.Format].Contains(stage)) e.Add("stage", "La etapa no corresponde al formato del torneo.");
        if (r.Stage == MatchStage.Grupo)
        {
            var group = t.Teams.Where(x => x.GroupIndex == r.Group).Select(x => x.TeamId).ToHashSet();
            if (r.Group is null || group.Count == 0) e.Add("group", "Selecciona un grupo.");
            else if (!e.Items.ContainsKey("homeId") && !e.Items.ContainsKey("awayId") && !(group.Contains(r.HomeId!.Value) && group.Contains(r.AwayId!.Value)))
                e.Add("awayId", "Ambos equipos deben pertenecer al grupo.");
        }
        if (r.Date is { } date && (date < t.StartDate || date > t.EndDate)) e.Add("date", "La fecha debe estar dentro del periodo del torneo.");

        if (!e.Items.ContainsKey("homeId") && !e.Items.ContainsKey("awayId") && r.HomeId is { } home && r.AwayId is { } away)
        {
            var others = db.Matches.AsNoTracking().Where(x => x.Id != editingId && x.Status != MatchStatus.Cancelado);
            if (r.Stage is { } st && st != MatchStage.Eliminatoria &&
                await others.AnyAsync(x => x.TournamentId == t.Id && x.Stage == st &&
                    ((x.HomeId == home && x.AwayId == away) || (x.HomeId == away && x.AwayId == home)), ct))
                e.Add("awayId", "Ese enfrentamiento ya está programado en esta etapa.");
            if (r.Date is { } d && !e.Items.ContainsKey("awayId") &&
                await others.AnyAsync(x => x.Date == d && (x.HomeId == home || x.AwayId == home || x.HomeId == away || x.AwayId == away), ct))
                e.Add("date", "Uno de los equipos ya juega ese día.");
        }
        if (r.RefereeId is { } referee && !await db.Users.AnyAsync(u => u.Id == referee && u.Active && u.Roles.Any(x => x.Role == Role.Arbitro), ct))
            e.Add("refereeId", "Selecciona un árbitro activo.");
        return (e, time);
    }

    private static void Apply(Match m, MatchRequest r, TimeOnly time)
    {
        m.TournamentId = r.TournamentId!.Value;
        m.Stage = r.Stage!.Value;
        m.Round = r.Round!.Value;
        m.Group = r.Stage == MatchStage.Grupo ? r.Group : null;
        m.HomeId = r.HomeId!.Value;
        m.AwayId = r.AwayId!.Value;
        m.Date = r.Date!.Value;
        m.Time = time;
        m.Venue = r.Venue?.Trim() ?? "";
        m.RefereeId = r.RefereeId;
    }

    /// <summary>Posición en la ronda eliminatoria: se conserva o se asigna la siguiente libre.</summary>
    private async Task<int?> SlotAsync(Match m, int? keep, CancellationToken ct)
    {
        if (m.Stage != MatchStage.Eliminatoria) return null;
        if (keep is not null) return keep;
        var max = await db.Matches.Where(x => x.TournamentId == m.TournamentId && x.Round == m.Round && x.BracketSlot != null && x.Id != m.Id)
            .MaxAsync(x => x.BracketSlot, ct);
        return (max ?? -1) + 1;
    }

    private async Task<bool> LaterKnockoutRoundExistsAsync(Match m, CancellationToken ct) =>
        m.Stage == MatchStage.Eliminatoria &&
        await db.Matches.AnyAsync(x => x.TournamentId == m.TournamentId && x.Stage == MatchStage.Eliminatoria && x.Round > m.Round, ct);

    private async Task<Score> ScoreAsync(Match m, CancellationToken ct) => (await MatchReadModel.ScoresAsync(db, [m], ct))[m.Id];

    private async Task<MatchDto> DtoAsync(Match m, Actor actor, CancellationToken ct) => (await ToDtosAsync([m], actor, ct))[0];

    private async Task<List<MatchDto>> ToDtosAsync(IReadOnlyList<Match> matches, Actor actor, CancellationToken ct)
    {
        var scores = await MatchReadModel.ScoresAsync(db, matches, ct);
        var squads = await MatchReadModel.SquadsAsync(db, matches.Select(m => m.Id).ToList(), ct);
        return matches.Select(m => MatchReadModel.ToDto(m, scores[m.Id], squads[m.Id], actor)).ToList();
    }

    /// <summary>Marca la fila como modificada: la rowversion cambia y se verifica la original.</summary>
    private void Touch(object entity) => db.Entry(entity).State = EntityState.Modified;

    private static OperationResult<T> Convert<T>(OperationResult<MatchDto> r) => new(r.Status, default, r.Errors, r.Message);

    private async Task<OperationResult<T>> InTransactionAsync<T>(Func<Task<OperationResult<T>>> work, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var result = await work();
                if (result.Status is OperationStatus.Ok or OperationStatus.Created or OperationStatus.NoContent) await tx.CommitAsync(ct);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult<T>.Conflict(Concurrent);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.BracketSlot))
        {
            return OperationResult<T>.Conflict(Concurrent);
        }
    }
}
