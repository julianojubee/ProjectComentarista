using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class ContratoJogadorTransfermarkt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "contratoate",
                table: "jogadores",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "contratoatualizadoem",
                table: "jogadores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "idtransfermarkt",
                table: "jogadores",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "noclubedesde",
                table: "jogadores",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "contratoate",
                table: "jogadores");

            migrationBuilder.DropColumn(
                name: "contratoatualizadoem",
                table: "jogadores");

            migrationBuilder.DropColumn(
                name: "idtransfermarkt",
                table: "jogadores");

            migrationBuilder.DropColumn(
                name: "noclubedesde",
                table: "jogadores");
        }
    }
}
