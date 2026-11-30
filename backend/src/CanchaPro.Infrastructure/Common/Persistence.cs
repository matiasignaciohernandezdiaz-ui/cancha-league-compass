using CanchaPro.Application;
using CanchaPro.Domain.Common;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Common;

internal static class PersistenceExtensions
{
    /// <summary>Registra una acción de negocio en la auditoría (sin datos personales completos ni secretos).</summary>
    public static void Audit(this CanchaProDbContext db, IClock clock, Guid? userId, string action, string? ip, string? details, string outcome = "ok") =>
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = clock.UtcNow,
            UserId = userId,
            Action = action,
            Outcome = outcome,
            IpAddress = ip,
            Details = details is { Length: > 200 } ? details[..200] : details,
        });

    /// <summary>
    /// Concurrencia optimista: si el cliente envía If-Match (la "version" que recibió), se usa como
    /// valor original de rowversion; si otro usuario modificó el registro, SaveChanges lanza
    /// DbUpdateConcurrencyException ⇒ 409. Devuelve false si el If-Match no es válido.
    /// </summary>
    public static bool ApplyIfMatch<T>(this CanchaProDbContext db, T entity, string? ifMatch) where T : VersionedEntity
    {
        if (string.IsNullOrWhiteSpace(ifMatch)) return true;
        var raw = ifMatch.Trim();
        if (raw.StartsWith("W/", StringComparison.Ordinal)) raw = raw[2..];
        raw = raw.Trim('"');
        try
        {
            var version = Convert.FromBase64String(raw);
            db.Entry(entity).Property(e => e.Version).OriginalValue = version;
            return version.AsSpan().SequenceEqual(entity.Version);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// SQL Server: error 2601/2627 con el nombre del índice en el mensaje (en cualquier idioma).
    /// SQLite: "UNIQUE constraint failed: Tabla.Col, …". Las violaciones de otros índices no coinciden.
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException ex, string indexName, string sqliteColumns) => ex.InnerException switch
    {
        Microsoft.Data.SqlClient.SqlException sql =>
            sql.Number is 2601 or 2627 && sql.Message.Contains($"'{indexName}'", StringComparison.Ordinal),
        { } inner when inner.GetType().FullName == "Microsoft.Data.Sqlite.SqliteException" =>
            inner.Message.Contains($"UNIQUE constraint failed: {sqliteColumns}'", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>SQL Server: error 547 (restricción FOREIGN KEY o CHECK); SQLite: "FOREIGN KEY constraint failed".</summary>
    public static bool IsForeignKeyViolation(this DbUpdateException ex) => ex.InnerException switch
    {
        Microsoft.Data.SqlClient.SqlException sql => sql.Number == 547 && sql.Message.Contains("FOREIGN KEY", StringComparison.Ordinal),
        { } inner when inner.GetType().FullName == "Microsoft.Data.Sqlite.SqliteException" =>
            inner.Message.Contains("FOREIGN KEY constraint failed", StringComparison.Ordinal),
        _ => false,
    };

    public static class UniqueIndexes
    {
        public static readonly (string Name, string Sqlite) TeamName = (NameKeys.Teams, "Teams.NameKey");
        public static readonly (string Name, string Sqlite) SeasonName = (NameKeys.Seasons, "Seasons.NameKey");
        public static readonly (string Name, string Sqlite) TournamentName = (NameKeys.Tournaments, "Tournaments.SeasonId, Tournaments.NameKey");
        public static readonly (string Name, string Sqlite) PlayerNumber = ("IX_Players_TeamId_Number", "Players.TeamId, Players.Number");
        public static readonly (string Name, string Sqlite) EnrollOrder = ("IX_TournamentTeams_TournamentId_EnrollOrder", "TournamentTeams.TournamentId, TournamentTeams.EnrollOrder");
        public static readonly (string Name, string Sqlite) GroupPosition = ("IX_TournamentTeams_TournamentId_GroupIndex_GroupPosition", "TournamentTeams.TournamentId, TournamentTeams.GroupIndex, TournamentTeams.GroupPosition");
        public static readonly (string Name, string Sqlite) BracketSlot = ("IX_Matches_TournamentId_Round_BracketSlot", "Matches.TournamentId, Matches.Round, Matches.BracketSlot");
        public static readonly (string Name, string Sqlite) NotificationRead = ("PK_NotificationReads", "NotificationReads.UserId, NotificationReads.NotificationId");
        public static readonly (string Name, string Sqlite) UserEmail = ("IX_Users_Email", "Users.Email");
        public static readonly (string Name, string Sqlite) Enrollment = ("PK_TournamentTeams", "TournamentTeams.TournamentId, TournamentTeams.TeamId");
    }

    public static bool IsUniqueViolation(this DbUpdateException ex, (string Name, string Sqlite) index) =>
        ex.IsUniqueViolation(index.Name, index.Sqlite);
}
