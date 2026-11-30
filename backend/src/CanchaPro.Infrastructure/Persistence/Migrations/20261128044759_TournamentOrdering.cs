using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanchaPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TournamentOrdering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EnrollOrder",
                table: "TournamentTeams",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "GroupPosition",
                table: "TournamentTeams",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TournamentTeams_TournamentId_EnrollOrder",
                table: "TournamentTeams",
                columns: new[] { "TournamentId", "EnrollOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TournamentTeams_TournamentId_GroupIndex_GroupPosition",
                table: "TournamentTeams",
                columns: new[] { "TournamentId", "GroupIndex", "GroupPosition" },
                unique: true,
                filter: "[GroupIndex] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TournamentTeams_EnrollOrder",
                table: "TournamentTeams",
                sql: "[EnrollOrder] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TournamentTeams_Group",
                table: "TournamentTeams",
                sql: "([GroupIndex] IS NULL AND [GroupPosition] IS NULL) OR ([GroupIndex] IS NOT NULL AND [GroupPosition] IS NOT NULL AND [GroupIndex] BETWEEN 0 AND 7 AND [GroupPosition] BETWEEN 0 AND 63)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TournamentTeams_TournamentId_EnrollOrder",
                table: "TournamentTeams");

            migrationBuilder.DropIndex(
                name: "IX_TournamentTeams_TournamentId_GroupIndex_GroupPosition",
                table: "TournamentTeams");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TournamentTeams_EnrollOrder",
                table: "TournamentTeams");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TournamentTeams_Group",
                table: "TournamentTeams");

            migrationBuilder.DropColumn(
                name: "EnrollOrder",
                table: "TournamentTeams");

            migrationBuilder.DropColumn(
                name: "GroupPosition",
                table: "TournamentTeams");
        }
    }
}
