using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class CompeticaoTerceiraZonaTabela : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "zonatopo3rotulo",
                table: "competicoes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "zonatopo3vagas",
                table: "competicoes",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "zonatopo3rotulo",
                table: "competicoes");

            migrationBuilder.DropColumn(
                name: "zonatopo3vagas",
                table: "competicoes");
        }
    }
}
