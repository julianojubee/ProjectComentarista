using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class GarantiaSeteDiasAssinatura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "canceladoem",
                table: "aspnetusers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "dataativacao",
                table: "aspnetusers",
                type: "timestamp with time zone",
                nullable: true);

            // Quem já foi ativado antes da garantia existir ganha a data da
            // ativação a partir do lançamento que o AtivarCadastro grava.
            migrationBuilder.Sql("""
                UPDATE aspnetusers u
                   SET dataativacao = p.dataregistro
                  FROM pagamentosusuario p
                 WHERE p.usuarioid = u.id
                   AND p.observacao = 'Ativação do cadastro (PIX da assinatura)'
                   AND u.dataativacao IS NULL;
                """);

            migrationBuilder.CreateTable(
                name: "cancelamentosassinatura",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    usuarioid = table.Column<string>(type: "text", nullable: false),
                    datasolicitacao = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    valor = table.Column<decimal>(type: "numeric", nullable: false),
                    chavepix = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    devolvidoem = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    devolvidopor = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cancelamentosassinatura", x => x.id);
                    table.ForeignKey(
                        name: "FK_cancelamentosassinatura_aspnetusers_usuarioid",
                        column: x => x.usuarioid,
                        principalTable: "aspnetusers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cancelamentosassinatura_devolvidoem",
                table: "cancelamentosassinatura",
                column: "devolvidoem");

            migrationBuilder.CreateIndex(
                name: "IX_cancelamentosassinatura_usuarioid",
                table: "cancelamentosassinatura",
                column: "usuarioid");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cancelamentosassinatura");

            migrationBuilder.DropColumn(
                name: "canceladoem",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "dataativacao",
                table: "aspnetusers");
        }
    }
}
