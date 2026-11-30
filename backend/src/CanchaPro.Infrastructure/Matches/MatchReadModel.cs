using System.Globalization;
using CanchaPro.Application.Matches;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Matches;

/// <summary>Marcadores derivados de eventos y proyección de partidos a DTO.</summary>
internal static class MatchReadModel
{
    public static async Task<Dictionary<Guid, Score>> ScoresAsync(CanchaProDbContext db, IReadOnlyCollection<Match> matches, CancellationToken ct)
    {
        var ids = matches.Select(m => m.Id).ToList();
        var events = await db.MatchEvents.AsNoTracking()
            .Where(e => ids.Contains(e.MatchId) && (e.Type == MatchEventType.Gol || e.Type == MatchEventType.Autogol))
            .Select(e => new { e.MatchId, e.Type, e.TeamId }).ToListAsync(ct);
        var byMatch = events.ToLookup(e => e.MatchId);
        return matches.ToDictionary(m => m.Id, m => MatchRules.ScoreOf(m.HomeId, byMatch[m.Id].Select(e => (e.Type, e.TeamId))));
    }

    public static async Task<ILookup<Guid, MatchSquadEntry>> SquadsAsync(CanchaProDbContext db, IReadOnlyCollection<Guid> matchIds, CancellationToken ct) =>
        (await db.MatchSquads.AsNoTracking().Where(s => matchIds.Contains(s.MatchId)).ToListAsync(ct)).ToLookup(s => s.MatchId);

    public static MatchDto ToDto(Match m, Score score, IEnumerable<MatchSquadEntry> squad, Actor actor)
    {
        var hasScore = MatchRules.WithScore.Contains(m.Status);
        var entries = squad.OrderBy(s => s.PlayerId).ToList();
        return new MatchDto(
            m.Id, m.TournamentId, m.Stage, m.Round, m.Group, m.HomeId, m.AwayId, m.Date,
            m.Time.ToString("HH:mm", CultureInfo.InvariantCulture), m.Venue, m.Status,
            hasScore ? score.Home : null, hasScore ? score.Away : null, m.HomePenalties, m.AwayPenalties,
            Authorization.Can(actor, PermissionAction.NotesView) ? m.Notes : null,
            entries.Where(s => s.Side == MatchSide.Home).Select(s => s.PlayerId).ToList(),
            entries.Where(s => s.Side == MatchSide.Away).Select(s => s.PlayerId).ToList(),
            m.RefereeId, Application.Common.Text.Version(m.Version));
    }

    public static MatchEventDto ToDto(MatchEvent e) =>
        new(e.Id, e.MatchId, e.Type, e.Minute, e.TeamId, e.PlayerId, e.AssistPlayerId, e.PlayerInId);
}
