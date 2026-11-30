using CanchaPro.Application.Common;
using CanchaPro.Application.Matches;
using CanchaPro.Application.Statistics;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Matches;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Statistics;

/// <summary>
/// Estadísticas de solo lectura. Las agregadas nunca incluyen torneos en borrador (ni para quien puede
/// verlos): ver un borrador no lo convierte en estadística oficial. La tabla de un torneo en borrador
/// solo la ve quien tiene tournament.viewDraft.
/// </summary>
internal sealed class StatisticsService(CanchaProDbContext db) : IStatisticsService
{
    private static readonly MatchEventType[] Counted = [MatchEventType.Gol, MatchEventType.Autogol, MatchEventType.Amarilla, MatchEventType.Roja];

    public async Task<StandingsDto?> StandingsAsync(Guid tournamentId, Actor actor, CancellationToken ct)
    {
        var t = await db.Tournaments.AsNoTracking().Include(x => x.Teams).FirstOrDefaultAsync(x => x.Id == tournamentId, ct);
        if (t is null || !Authorization.CanSeeTournament(actor, t.Status)) return null;

        var matches = await db.Matches.AsNoTracking().Where(m => m.TournamentId == tournamentId).ToListAsync(ct);
        var scores = await MatchReadModel.ScoresAsync(db, matches, ct);
        IEnumerable<PlayedMatch> Played(IEnumerable<Match> source) => source
            .Where(m => m.Status == MatchStatus.Finalizado)
            .Select(m => new PlayedMatch(m.HomeId, m.AwayId, m.Date, m.Time, scores[m.Id]));

        var rows = new List<StandingRowDto>();
        if (t.Format == TournamentFormat.Liga)
        {
            var teams = t.Teams.OrderBy(x => x.EnrollOrder).Select(x => x.TeamId).ToList();
            rows.AddRange(Standings.Compute(teams, Played(matches.Where(m => m.Stage == MatchStage.Liga))).Select(r => StatisticsRules.Row(r, null)));
        }
        else if (t.Format == TournamentFormat.Grupos)
        {
            foreach (var group in t.Teams.Where(x => x.GroupIndex is not null).GroupBy(x => x.GroupIndex!.Value).OrderBy(g => g.Key))
            {
                var teams = group.OrderBy(x => x.GroupPosition).Select(x => x.TeamId).ToList();
                rows.AddRange(Standings.Compute(teams, Played(matches.Where(m => m.Stage == MatchStage.Grupo && m.Group == group.Key)))
                    .Select(r => StatisticsRules.Row(r, group.Key)));
            }
        }

        var knockout = matches.Where(m => m.Stage == MatchStage.Eliminatoria).OrderBy(m => m.Round).ThenBy(m => m.BracketSlot).ToList();
        List<BracketRoundDto>? rounds = null;
        if (knockout.Count > 0 || t.Format == TournamentFormat.Eliminacion)
        {
            var squads = await MatchReadModel.SquadsAsync(db, knockout.Select(m => m.Id).ToList(), ct);
            rounds = knockout.GroupBy(m => m.Round)
                .Select(g => new BracketRoundDto(g.Key, g.Select(m => MatchReadModel.ToDto(m, scores[m.Id], squads[m.Id], actor)).ToList()))
                .ToList();
        }
        return new StandingsDto(rows, rounds);
    }

    public async Task<IReadOnlyList<PlayerStatsDto>> PlayersAsync(StatsQuery query, CancellationToken ct)
    {
        var (matches, events) = await ScopeAsync(query, ct);
        var ids = matches.Select(m => m.Id).ToList();
        var squads = await db.MatchSquads.AsNoTracking().Where(s => ids.Contains(s.MatchId))
            .Select(s => new SquadEntry(s.MatchId, s.PlayerId)).ToListAsync(ct);
        var players = db.Players.AsNoTracking();
        if (query.TeamId is { } team) players = players.Where(p => p.TeamId == team);
        var names = await players.Select(p => new PlayerName(p.Id, p.FirstName, p.LastName)).ToListAsync(ct);
        return StatisticsRules.Players(names, matches, squads, events);
    }

    public async Task<IReadOnlyList<TeamPerformanceDto>> TeamsAsync(StatsQuery query, CancellationToken ct)
    {
        var (matches, events) = await ScopeAsync(query, ct);
        // La tabla necesita a todos los equipos (los rivales cuentan); el filtro por equipo se aplica al resultado.
        var ids = (await db.Teams.AsNoTracking().Select(t => new { t.Id, t.Name }).ToListAsync(ct))
            .OrderBy(t => t.Name, Text.Spanish).ThenBy(t => t.Id)
            .Select(t => t.Id).ToList();
        var rows = StatisticsRules.Teams(ids, matches, events);
        return query.TeamId is { } team ? rows.Where(r => r.TeamId == team).ToList() : rows;
    }

    public async Task<DashboardSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var (matches, _) = await ScopeAsync(new StatsQuery(null, null, null), ct);
        var active = (await db.Tournaments.AsNoTracking().Where(t => t.Status == TournamentStatus.EnCurso)
                .Select(t => new { t.Id, t.Name, t.StartDate }).ToListAsync(ct))
            .OrderBy(t => t.StartDate).ThenBy(t => t.Name, Text.Spanish).ThenBy(t => t.Id).Select(t => t.Name).ToList();
        return new DashboardSummaryDto(
            await db.Teams.CountAsync(ct),
            await db.Teams.CountAsync(t => t.Status == TeamStatus.Activo, ct),
            await db.Players.CountAsync(ct),
            active.Count, active, matches.Count, matches.Sum(m => m.Score.Home + m.Score.Away));
    }

    /// <summary>Partidos finalizados del alcance (sin borradores) y sus eventos de gol y tarjeta.</summary>
    private async Task<(List<FinishedMatch> Matches, List<StatEvent> Events)> ScopeAsync(StatsQuery query, CancellationToken ct)
    {
        var q = db.Matches.AsNoTracking().Where(m => m.Status == MatchStatus.Finalizado && m.Tournament!.Status != TournamentStatus.Borrador);
        if (query.TournamentId is { } t) q = q.Where(m => m.TournamentId == t);
        if (query.SeasonId is { } s) q = q.Where(m => m.Tournament!.SeasonId == s);
        var matches = await q.ToListAsync(ct);
        var ids = matches.Select(m => m.Id).ToList();
        var events = await db.MatchEvents.AsNoTracking().Where(e => ids.Contains(e.MatchId) && Counted.Contains(e.Type))
            .Select(e => new StatEvent(e.MatchId, e.Type, e.TeamId, e.PlayerId, e.AssistPlayerId)).ToListAsync(ct);
        var scores = events.ToLookup(e => e.MatchId);
        var finished = matches.Select(m => new FinishedMatch(m.Id, m.HomeId, m.AwayId, m.Date, m.Time,
            MatchRules.ScoreOf(m.HomeId, scores[m.Id].Select(e => (e.Type, e.TeamId))))).ToList();
        return (finished, events);
    }
}
