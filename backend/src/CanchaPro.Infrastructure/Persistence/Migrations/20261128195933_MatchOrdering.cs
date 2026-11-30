using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanchaPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MatchOrdering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MatchEvents_MatchId",
                table: "MatchEvents");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "MatchEvents",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<int>(
                name: "BracketSlot",
                table: "Matches",
                type: "int",
                nullable: true);

            // Datos previos: eventos con la hora de la migración y posiciones deterministas en cada ronda eliminatoria.
            // EXEC: en el script idempotente las columnas nuevas aún no existen cuando se compila el lote.
            migrationBuilder.Sql("EXEC(N'UPDATE [MatchEvents] SET [CreatedAt] = SYSUTCDATETIME();');");
            migrationBuilder.Sql(
                """
                EXEC(N'WITH slots AS (
                    SELECT [BracketSlot], ROW_NUMBER() OVER (PARTITION BY [TournamentId], [Round] ORDER BY [Date], [Time], [Id]) - 1 AS [Slot]
                    FROM [Matches] WHERE [Stage] = ''eliminatoria'')
                UPDATE slots SET [BracketSlot] = [Slot];');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_MatchEvents_MatchId_Minute_CreatedAt",
                table: "MatchEvents",
                columns: new[] { "MatchId", "Minute", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_TournamentId_Round_BracketSlot",
                table: "Matches",
                columns: new[] { "TournamentId", "Round", "BracketSlot" },
                unique: true,
                filter: "[BracketSlot] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Matches_BracketSlot",
                table: "Matches",
                sql: "([Stage] = 'eliminatoria' AND [BracketSlot] IS NOT NULL AND [BracketSlot] >= 0) OR ([Stage] <> 'eliminatoria' AND [BracketSlot] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MatchEvents_MatchId_Minute_CreatedAt",
                table: "MatchEvents");

            migrationBuilder.DropIndex(
                name: "IX_Matches_TournamentId_Round_BracketSlot",
                table: "Matches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Matches_BracketSlot",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "MatchEvents");

            migrationBuilder.DropColumn(
                name: "BracketSlot",
                table: "Matches");

            migrationBuilder.CreateIndex(
                name: "IX_MatchEvents_MatchId",
                table: "MatchEvents",
                column: "MatchId");
        }
    }
}
