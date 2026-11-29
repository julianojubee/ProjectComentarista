using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ControleFutebolWeb.Migrations
{
    /// <inheritdoc />
    public partial class CadastroPublicoAssinatura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "bairro",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "cadastropendente",
                table: "aspnetusers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "cep",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cidade",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "complemento",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cpf",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "datacadastro",
                table: "aspnetusers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "datanascimento",
                table: "aspnetusers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "logradouro",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "numeroendereco",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefone",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "uf",
                table: "aspnetusers",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_aspnetusers_cpf",
                table: "aspnetusers",
                column: "cpf",
                unique: true,
                filter: "cpf IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_aspnetusers_cpf",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "bairro",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "cadastropendente",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "cep",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "cidade",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "complemento",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "cpf",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "datacadastro",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "datanascimento",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "logradouro",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "numeroendereco",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "telefone",
                table: "aspnetusers");

            migrationBuilder.DropColumn(
                name: "uf",
                table: "aspnetusers");
        }
    }
}
