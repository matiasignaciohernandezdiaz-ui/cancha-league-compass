using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Seasons;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Application.Matches;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Matches;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Tournaments;

/// <summary>
/// Torneos. Lectura pública salvo borradores (404 sin tournament.viewDraft, también en subrutas).
/// Escritura: competition.manage, comprobado ANTES de cargar el torneo, así la respuesta (403) no
/// revela si existe un borrador. Toda operación que cambia inscripciones, grupos, estado o partidos
/// "toca" la fila del torneo dentro de una transacción: la rowversion hace que dos operaciones
/// simultáneas no puedan aplicarse ambas (la segunda recibe 409).
/// </summary>
internal sealed class TournamentService(CanchaProDbContext db, IClock clock, AccessDenials denials) : ITournamentService
{
    private const string Archived = "El torneo está archivado: solo puede volver a finalizado.";
    private const string Concurrent = "El torneo fue modificado por otra persona. Recarga e intenta de nuevo.";

    public async Task<IReadOnlyList<TournamentDto>> ListAsync(TournamentQuery query, Actor actor, CancellationToken ct)
    {
        var q = db.Tournaments.AsNoTracking().Include(t => t.Teams).AsQueryable();
        if (!Authorization.Can(actor, PermissionAction.TournamentViewDraft)) q = q.Where(t => t.Status != TournamentStatus.Borrador);
        if (query.SeasonId is { } s) q = q.Where(t => t.SeasonId == s);
        if (query.Format is { } f) q = q.Where(t => t.Format == f);
        if (query.Status is { } st) q = q.Where(t => t.Status == st);
        var list = await q.ToListAsync(ct);
        var term = Text.Normalize(query.Q is { Length: > TournamentRules.QueryMax } x ? x[..TournamentRules.QueryMax] : query.Q);
        return list.Where(t => term.Length == 0 || Text.Normalize(t.Name).Contains(term, StringComparison.Ordinal))
            .OrderByDescending(t => t.StartDate).ThenBy(t => t.Name, StringComparer.Ordinal)
            .Select(ToDto).ToList();
    }

    public async Task<TournamentDto?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var t = await db.Tournaments.AsNoTracking().Include(x => x.Teams).FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is not null && Authorization.CanSeeTournament(actor, t.Status) ? ToDto(t) : null;
    }

    public async Task<OperationResult<TournamentDto>> CreateAsync(TournamentRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, null, ctx, ct);
        var errors = await ValidateAsync(request, Guid.Empty, ct);
        if (errors.Any) return OperationResult<TournamentDto>.Invalid(errors.Items);

        var t = new Tournament { Name = "", Status = TournamentStatus.Borrador };
        Apply(t, request);
        db.Tournaments.Add(t);
        db.Audit(clock, actor.UserId, "tournament.create", ctx.IpAddress, t.Id.ToString());
        return await SaveAsync(() => OperationResult<TournamentDto>.Created(ToDto(t)), nameConflict: true, ct);
    }

    public async Task<OperationResult<TournamentDto>> UpdateAsync(Guid id, TournamentRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (t.Status == TournamentStatus.Archivado) return OperationResult<TournamentDto>.Rule(Archived);
        if (!db.ApplyIfMatch(t, ifMatch)) return OperationResult<TournamentDto>.Conflict(Concurrent);

        var errors = await ValidateAsync(request, id, ct);
        // Formato bloqueado si el torneo está activo o tiene partidos.
        var locked = !TournamentRules.InscriptionsOpen(t.Status) || await HasMatchesAsync(id, ct);
        var grupos = request.Format == TournamentFormat.Grupos;
        if (locked && !errors.Items.ContainsKey("format") &&
            (request.Format != t.Format || (grupos ? request.GroupCount : null) != t.GroupCount ||
             (grupos ? request.QualifiersPerGroup : null) != t.QualifiersPerGroup))
            errors.Add("format", "El formato no se puede cambiar: el torneo ya está activo o tiene partidos.");
        if (errors.Any) return OperationResult<TournamentDto>.Invalid(errors.Items);

        Apply(t, request);
        if (t.Format != TournamentFormat.Grupos)
            foreach (var e in t.Teams) (e.GroupIndex, e.GroupPosition) = (null, null);
        db.Audit(clock, actor.UserId, "tournament.update", ctx.IpAddress, id.ToString());
        return await SaveAsync(() => OperationResult<TournamentDto>.Ok(ToDto(t)), nameConflict: true, ct);
    }

    /// <summary>
    /// Con historial deportivo (partidos iniciados o jugados, eventos o sanciones) ⇒ 409, se archiva.
    /// Sin historial: elimina sus partidos programados o cancelados (con convocatorias) e inscripciones.
    /// </summary>
    public async Task<OperationResult<TournamentDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        var t = await db.Tournaments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (t.Status == TournamentStatus.Archivado) return OperationResult<TournamentDto>.Rule(Archived);

        return await InTransactionAsync(async () =>
        {
            // Se relee en cada intento: si SQL Server elige esta operación como víctima de un bloqueo mutuo
            // (p. ej. con alguien que lo elige como preferido), el reintento parte de la versión actual.
            db.ChangeTracker.Clear();
            t = await db.Tournaments.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return OperationResult<TournamentDto>.NotFound();
            var matches = db.Matches.Where(m => m.TournamentId == id).Select(m => m.Id);
            if (await db.Matches.AnyAsync(m => m.TournamentId == id && TournamentRules.PlayedMatch.Contains(m.Status), ct) ||
                await db.MatchEvents.AnyAsync(e => matches.Contains(e.MatchId), ct) ||
                await db.Sanctions.AnyAsync(s => s.TournamentId == id, ct))
                return OperationResult<TournamentDto>.Conflict(
                    "Tiene historial deportivo (partidos jugados, eventos o sanciones). Para conservarlo, finalízalo y archívalo en lugar de eliminarlo.");

            Touch(t); // si otra operación lo cambia a la vez, una de las dos falla
            await db.SaveChangesAsync(ct);
            // La fila del torneo ya está bloqueada: quien intente elegirlo como preferido espera y luego falla
            // la clave foránea (400 en el perfil). Las preferencias existentes se limpian aquí.
            await db.Users.Where(u => u.DefaultTournamentId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DefaultTournamentId, (Guid?)null), ct);
            await db.MatchSquads.Where(s => matches.Contains(s.MatchId)).ExecuteDeleteAsync(ct);
            await db.Matches.Where(m => m.TournamentId == id).ExecuteDeleteAsync(ct);
            await db.TournamentTeams.Where(x => x.TournamentId == id).ExecuteDeleteAsync(ct);
            db.Tournaments.Remove(t);
            db.Audit(clock, actor.UserId, "tournament.delete", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<TournamentDto>.NoContent();
        }, ct);
    }

    public async Task<OperationResult<TournamentDto>> ChangeStatusAsync(Guid id, TournamentStatus? target, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        if (target is null) return OperationResult<TournamentDto>.Invalid(new ValidationErrors().Add("status", "Indica el estado.").Items);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (!db.ApplyIfMatch(t, ifMatch)) return OperationResult<TournamentDto>.Conflict(Concurrent);

        return await InTransactionAsync(async () =>
        {
            var error = await TransitionErrorAsync(t, target.Value, ct);
            if (error is not null) return OperationResult<TournamentDto>.Rule(error);
            var from = t.Status;
            t.Status = target.Value;
            db.Audit(clock, actor.UserId, "tournament.status", ctx.IpAddress, $"{id} {from}->{target}");
            await db.SaveChangesAsync(ct);
            return OperationResult<TournamentDto>.Ok(ToDto(t));
        }, ct);
    }

    private async Task<string?> TransitionErrorAsync(Tournament t, TournamentStatus to, CancellationToken ct)
    {
        if (!TournamentRules.NextStatuses[t.Status].Contains(to)) return "Ese cambio de estado no está permitido.";
        if (to == TournamentStatus.EnCurso)
            return TournamentRules.FormatRuleError(t.Format, t.Teams.Count, t.GroupCount, t.QualifiersPerGroup);
        if (to == TournamentStatus.Finalizado && t.Status == TournamentStatus.EnCurso)
        {
            var n = await db.Matches.CountAsync(m => m.TournamentId == t.Id && TournamentRules.PendingMatch.Contains(m.Status), ct);
            if (n > 0) return $"Quedan {n} partido{(n == 1 ? "" : "s")} sin finalizar.";
        }
        if (to is TournamentStatus.Borrador or TournamentStatus.Inscripciones && await HasMatchesAsync(t.Id, ct))
            return "El torneo ya tiene partidos.";
        return null;
    }

    public async Task<OperationResult<TournamentDto>> EnrollAsync(Guid id, Guid? teamId, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        if (teamId is null || teamId == Guid.Empty)
            return OperationResult<TournamentDto>.Invalid(new ValidationErrors().Add("teamId", "Selecciona un equipo.").Items);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (!TournamentRules.InscriptionsOpen(t.Status))
            return OperationResult<TournamentDto>.Rule("Las inscripciones solo se modifican en torneos en borrador o con inscripciones abiertas.");
        // El equipo se valida contra la BD; solo equipos activos.
        var status = await db.Teams.Where(x => x.Id == teamId).Select(x => (TeamStatus?)x.Status).FirstOrDefaultAsync(ct);
        if (status is null) return OperationResult<TournamentDto>.Invalid(new ValidationErrors().Add("teamId", "El equipo no existe.").Items);
        if (status != TeamStatus.Activo)
            return OperationResult<TournamentDto>.Invalid(new ValidationErrors().Add("teamId", "Solo se pueden inscribir equipos activos.").Items);
        if (t.Teams.Any(x => x.TeamId == teamId)) return OperationResult<TournamentDto>.Conflict("El equipo ya está inscrito.");

        return await InTransactionAsync(async () =>
        {
            t.Teams.Add(new TournamentTeam { TournamentId = id, TeamId = teamId.Value, EnrollOrder = t.Teams.Count == 0 ? 0 : t.Teams.Max(x => x.EnrollOrder) + 1 });
            Touch(t);
            db.Audit(clock, actor.UserId, "tournament.enroll", ctx.IpAddress, $"{id} {teamId}");
            await db.SaveChangesAsync(ct);
            return OperationResult<TournamentDto>.Ok(ToDto(t));
        }, ct);
    }

    public async Task<OperationResult<TournamentDto>> WithdrawAsync(Guid id, Guid teamId, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (!TournamentRules.InscriptionsOpen(t.Status))
            return OperationResult<TournamentDto>.Rule("Las inscripciones solo se modifican en torneos en borrador o con inscripciones abiertas.");
        var entry = t.Teams.FirstOrDefault(x => x.TeamId == teamId);
        if (entry is null) return OperationResult<TournamentDto>.Rule("El equipo no está inscrito.");

        return await InTransactionAsync(async () =>
        {
            if (await db.Matches.AnyAsync(m => m.TournamentId == id && (m.HomeId == teamId || m.AwayId == teamId), ct))
                return OperationResult<TournamentDto>.Conflict("No se puede retirar: el equipo ya tiene partidos en este torneo.");
            t.Teams.Remove(entry);
            db.TournamentTeams.Remove(entry);
            Touch(t);
            db.Audit(clock, actor.UserId, "tournament.withdraw", ctx.IpAddress, $"{id} {teamId}");
            await db.SaveChangesAsync(ct);
            return OperationResult<TournamentDto>.Ok(ToDto(t));
        }, ct);
    }

    public async Task<OperationResult<TournamentDto>> SetGroupsAsync(Guid id, IReadOnlyList<IReadOnlyList<Guid>>? groups, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await DenyAsync(actor, id, ctx, ct);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<TournamentDto>.NotFound();
        if (!db.ApplyIfMatch(t, ifMatch)) return OperationResult<TournamentDto>.Conflict(Concurrent);
        if (t.Format != TournamentFormat.Grupos) return OperationResult<TournamentDto>.Rule("El torneo no es de grupos.");
        if (t.Status is TournamentStatus.Finalizado or TournamentStatus.Archivado) return OperationResult<TournamentDto>.Rule("El torneo ya terminó.");

        return await InTransactionAsync(async () =>
        {
            if (await db.Matches.AnyAsync(m => m.TournamentId == id && m.Stage == MatchStage.Grupo, ct))
                return OperationResult<TournamentDto>.Rule("La fase de grupos ya fue generada.");
            var error = TournamentRules.GroupsError(t.GroupCount, EnrolledIds(t), groups);
            if (error is not null) return OperationResult<TournamentDto>.Rule(error);

            // Dos pasos para no chocar con el índice único (grupo, posición) al reordenar.
            foreach (var e in t.Teams) (e.GroupIndex, e.GroupPosition) = (null, null);
            Touch(t);
            await db.SaveChangesAsync(ct);
            for (var g = 0; g < groups!.Count; g++)
                for (var p = 0; p < groups[g].Count; p++)
                {
                    var e = t.Teams.First(x => x.TeamId == groups[g][p]);
                    (e.GroupIndex, e.GroupPosition) = (g, p);
                }
            db.Audit(clock, actor.UserId, "tournament.groups", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            return OperationResult<TournamentDto>.Ok(ToDto(t));
        }, ct);
    }

    /// <summary>
    /// Transaccional e idempotente: si la fase ya existe responde 409 sin
    /// crear nada; dos solicitudes simultáneas no pueden crear dos calendarios (rowversion del torneo).
    /// </summary>
    public async Task<OperationResult<GenerateResponse>> GenerateScheduleAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await denials.DenyAsync<GenerateResponse>(actor, PermissionAction.CompetitionManage, "tournament", id, ctx, ct);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<GenerateResponse>.NotFound();
        if (t.Status != TournamentStatus.EnCurso) return OperationResult<GenerateResponse>.Rule("Activa el torneo antes de generar el calendario.");

        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var stage = t.Format switch { TournamentFormat.Liga => MatchStage.Liga, TournamentFormat.Grupos => MatchStage.Grupo, _ => MatchStage.Eliminatoria };
                if (await db.Matches.AnyAsync(m => m.TournamentId == id && m.Stage == stage, ct))
                    return OperationResult<GenerateResponse>.Conflict(stage switch
                    {
                        MatchStage.Liga => "El calendario de liga ya existe.",
                        MatchStage.Grupo => "La fase de grupos ya fue generada.",
                        _ => "Las llaves ya fueron generadas.",
                    });
                var groups = Groups(t);
                if (t.Format == TournamentFormat.Grupos && TournamentRules.GroupsError(t.GroupCount, EnrolledIds(t), groups) is { } gErr)
                    return OperationResult<GenerateResponse>.Rule(gErr);
                var (planned, error) = Fixtures.Schedule(t.Format, t.StartDate, t.EndDate, EnrolledIds(t), groups);
                if (error is not null) return OperationResult<GenerateResponse>.Rule(error);

                return await SaveGeneratedAsync(t, planned!, "tournament.schedule", actor, ctx, tx, ct);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult<GenerateResponse>.Conflict(Concurrent);
        }
    }

    /// <summary>
    /// Siguiente ronda eliminatoria o cruces tras la fase de grupos. Si dos solicitudes llegan a la vez,
    /// la rowversion del torneo deja pasar solo una; repetirla tras generarla responde 422 (ronda abierta).
    /// </summary>
    public async Task<OperationResult<GenerateResponse>> GenerateNextRoundAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!CanManage(actor)) return await denials.DenyAsync<GenerateResponse>(actor, PermissionAction.CompetitionManage, "tournament", id, ctx, ct);
        var t = await LoadAsync(id, ct);
        if (t is null) return OperationResult<GenerateResponse>.NotFound();
        if (t.Status != TournamentStatus.EnCurso) return OperationResult<GenerateResponse>.Rule("El torneo debe estar en curso.");

        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var matches = await db.Matches.AsNoTracking().Where(m => m.TournamentId == id).ToListAsync(ct);
                var scores = await MatchReadModel.ScoresAsync(db, matches, ct);
                var own = matches.Select(m => new ScoredMatch(m.Stage, m.Round, m.Group, m.BracketSlot, m.HomeId, m.AwayId, m.Date, m.Time,
                    m.Status, MatchRules.WithScore.Contains(m.Status) ? scores[m.Id] : null, m.HomePenalties, m.AwayPenalties)).ToList();
                var (planned, error) = Fixtures.NextRound(t.Format, t.StartDate, t.EndDate, t.QualifiersPerGroup, Groups(t), own);
                if (error is not null) return OperationResult<GenerateResponse>.Rule(error);
                return await SaveGeneratedAsync(t, planned!, "tournament.next-round", actor, ctx, tx, ct);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult<GenerateResponse>.Conflict(Concurrent);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.BracketSlot))
        {
            return OperationResult<GenerateResponse>.Conflict(Concurrent);
        }
    }

    private async Task<OperationResult<GenerateResponse>> SaveGeneratedAsync(
        Tournament t, IReadOnlyList<NewMatch> planned, string action, Actor actor, RequestContext ctx,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken ct)
    {
        var created = planned.Select(m => new Match
        {
            TournamentId = t.Id, Stage = m.Stage, Round = m.Round, Group = m.Group, BracketSlot = m.BracketSlot,
            HomeId = m.HomeId, AwayId = m.AwayId, Date = m.Date, Time = Fixtures.DefaultTime, Venue = Fixtures.DefaultVenue,
            Status = MatchStatus.Programado,
        }).ToList();
        db.Matches.AddRange(created);
        Touch(t);
        db.Audit(clock, actor.UserId, action, ctx.IpAddress, $"{t.Id} {created.Count}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return OperationResult<GenerateResponse>.Ok(new GenerateResponse(
            created.Select(m => MatchReadModel.ToDto(m, new Score(0, 0), [], actor)).ToList()));
    }

    private static bool CanManage(Actor actor) => Authorization.Can(actor, PermissionAction.CompetitionManage);

    private Task<OperationResult<TournamentDto>> DenyAsync(Actor actor, Guid? id, RequestContext ctx, CancellationToken ct) =>
        denials.DenyAsync<TournamentDto>(actor, PermissionAction.CompetitionManage, "tournament", id, ctx, ct);

    private Task<Tournament?> LoadAsync(Guid id, CancellationToken ct) =>
        db.Tournaments.Include(t => t.Teams).FirstOrDefaultAsync(t => t.Id == id, ct);

    private Task<bool> HasMatchesAsync(Guid id, CancellationToken ct) => db.Matches.AnyAsync(m => m.TournamentId == id, ct);

    /// <summary>Marca la fila del torneo como modificada: la rowversion cambia y se verifica la original.</summary>
    private void Touch(Tournament t) => db.Entry(t).State = EntityState.Modified;

    private async Task<ValidationErrors> ValidateAsync(TournamentRequest request, Guid id, CancellationToken ct)
    {
        var errors = TournamentRules.Validate(request);
        if (!errors.Items.ContainsKey("seasonId") && !await db.Seasons.AnyAsync(s => s.Id == request.SeasonId, ct))
            errors.Add("seasonId", "Selecciona una temporada.");
        if (!errors.Items.ContainsKey("name") && !errors.Items.ContainsKey("seasonId"))
        {
            var normalized = Text.Normalize(request.Name);
            if (await db.Tournaments.AnyAsync(t => t.SeasonId == request.SeasonId && t.Id != id && t.NameKey == normalized, ct)) errors.Add("name", "Ya existe un torneo con ese nombre en la temporada.");
        }
        return errors;
    }

    private static void Apply(Tournament t, TournamentRequest r)
    {
        var grupos = r.Format == TournamentFormat.Grupos;
        t.Name = r.Name!.Trim();
        t.Description = r.Description?.Trim() ?? "";
        t.SeasonId = r.SeasonId!.Value;
        t.Format = r.Format!.Value;
        t.StartDate = r.StartDate!.Value;
        t.EndDate = r.EndDate!.Value;
        t.GroupCount = grupos ? r.GroupCount : null;
        t.QualifiersPerGroup = grupos ? r.QualifiersPerGroup : null;
    }

    private async Task<OperationResult<TournamentDto>> SaveAsync(Func<OperationResult<TournamentDto>> onSuccess, bool nameConflict, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return onSuccess();
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult<TournamentDto>.Conflict(Concurrent);
        }
        catch (DbUpdateException ex) when (nameConflict && ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.TournamentName))
        {
            return OperationResult<TournamentDto>.Invalid(new ValidationErrors().Add("name", "Ya existe un torneo con ese nombre en la temporada.").Items);
        }
    }

    /// <summary>Ejecuta en transacción (con la estrategia de reintentos); solo confirma si el resultado es éxito.</summary>
    private async Task<OperationResult<TournamentDto>> InTransactionAsync(Func<Task<OperationResult<TournamentDto>>> work, CancellationToken ct)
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
            return OperationResult<TournamentDto>.Conflict(Concurrent);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.EnrollOrder) ||
                                           ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.GroupPosition) ||
                                           ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.Enrollment))
        {
            return OperationResult<TournamentDto>.Conflict(Concurrent);
        }
    }

    private static List<Guid> EnrolledIds(Tournament t) => t.Teams.OrderBy(x => x.EnrollOrder).Select(x => x.TeamId).ToList();

    private static List<IReadOnlyList<Guid>>? Groups(Tournament t)
    {
        if (t.Format != TournamentFormat.Grupos || t.Teams.All(x => x.GroupIndex is null)) return null;
        return Enumerable.Range(0, t.GroupCount ?? 0)
            .Select(g => (IReadOnlyList<Guid>)t.Teams.Where(x => x.GroupIndex == g).OrderBy(x => x.GroupPosition).Select(x => x.TeamId).ToList())
            .ToList();
    }

    internal static TournamentDto ToDto(Tournament t) =>
        new(t.Id, t.Name, t.Description, t.SeasonId, t.Format, t.StartDate, t.EndDate, t.Status, EnrolledIds(t),
            t.GroupCount, t.QualifiersPerGroup, Groups(t), Text.Version(t.Version));
}
