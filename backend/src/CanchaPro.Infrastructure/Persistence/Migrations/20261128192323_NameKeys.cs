using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanchaPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NameKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // NameKey solo lo calcula la aplicación: con registros existentes no hay forma segura de generarlo en SQL.
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [Teams]) OR EXISTS (SELECT 1 FROM [Seasons]) OR EXISTS (SELECT 1 FROM [Tournaments])
                    THROW 50001, N'Migración NameKeys detenida: Teams, Seasons y Tournaments deben estar vacías. No se modificó nada.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_Tournaments_SeasonId",
                table: "Tournaments");

            migrationBuilder.DropIndex(
                name: "IX_Teams_Name",
                table: "Teams");

            migrationBuilder.DropIndex(
                name: "IX_Seasons_Name",
                table: "Seasons");

            migrationBuilder.AddColumn<string>(
                name: "NameKey",
                table: "Tournaments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.AddColumn<string>(
                name: "NameKey",
                table: "Teams",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.AddColumn<string>(
                name: "NameKey",
                table: "Seasons",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.CreateIndex(
                name: "UX_Tournaments_SeasonId_NameKey",
                table: "Tournaments",
                columns: new[] { "SeasonId", "NameKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Teams_NameKey",
                table: "Teams",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Seasons_NameKey",
                table: "Seasons",
                column: "NameKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Tournaments_SeasonId_NameKey",
                table: "Tournaments");

            migrationBuilder.DropIndex(
                name: "UX_Teams_NameKey",
                table: "Teams");

            migrationBuilder.DropIndex(
                name: "UX_Seasons_NameKey",
                table: "Seasons");

            migrationBuilder.DropColumn(
                name: "NameKey",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "NameKey",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "NameKey",
                table: "Seasons");

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_SeasonId",
                table: "Tournaments",
                column: "SeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_Teams_Name",
                table: "Teams",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Seasons_Name",
                table: "Seasons",
                column: "Name",
                unique: true);
        }
    }
}
