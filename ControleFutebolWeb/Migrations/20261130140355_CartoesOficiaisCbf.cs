using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class CartoesOficiaisCbf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cbftabela",
                table: "competicoes",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cartoesoficiaistimes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    competicaoid = table.Column<int>(type: "integer", nullable: false),
                    temporada = table.Column<int>(type: "integer", nullable: false),
                    timeid = table.Column<int>(type: "integer", nullable: false),
                    amarelos = table.Column<int>(type: "integer", nullable: false),
                    vermelhos = table.Column<int>(type: "integer", nullable: false),
                    rodada = table.Column<int>(type: "integer", nullable: true),
                    codigofonte = table.Column<string>(type: "text", nullable: true),
                    fonte = table.Column<string>(type: "text", nullable: false),
                    atualizadoem = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cartoesoficiaistimes", x => x.id);
                    table.ForeignKey(
                        name: "FK_cartoesoficiaistimes_competicoes_competicaoid",
                        column: x => x.competicaoid,
                        principalTable: "competicoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_cartoesoficiaistimes_times_timeid",
                        column: x => x.timeid,
                        principalTable: "times",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cartoesoficiaistimes_competicaoid_temporada_timeid",
                table: "cartoesoficiaistimes",
                columns: new[] { "competicaoid", "temporada", "timeid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cartoesoficiaistimes_timeid",
                table: "cartoesoficiaistimes",
                column: "timeid");

            // Brasileirão Série A (liga 71 da api-football): cartões oficiais da tabela da CBF.
            migrationBuilder.Sql(
                "UPDATE competicoes SET cbftabela = 'campeonato-brasileiro/serie-a' WHERE idapi = 71 AND cbftabela IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cartoesoficiaistimes");

            migrationBuilder.DropColumn(
                name: "cbftabela",
                table: "competicoes");
        }
    }
}
