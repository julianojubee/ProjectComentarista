using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class ValorMercadoETransferencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "valormercado",
                table: "jogadores",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "jogadorestransferencias",
                columns: table => new
                {
                    jogadorid = table.Column<int>(type: "integer", nullable: false),
                    dados = table.Column<string>(type: "jsonb", nullable: false),
                    atualizadoem = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jogadorestransferencias", x => x.jogadorid);
                    table.ForeignKey(
                        name: "FK_jogadorestransferencias_jogadores_jogadorid",
                        column: x => x.jogadorid,
                        principalTable: "jogadores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Em produção o AtualizadorTransfermarkt lê o banco com um usuário que só
            // enxerga as tabelas liberadas. No banco local ele não existe.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'atualizador') THEN
                        GRANT SELECT ON jogadorestransferencias TO atualizador;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jogadorestransferencias");

            migrationBuilder.DropColumn(
                name: "valormercado",
                table: "jogadores");
        }
    }
}
