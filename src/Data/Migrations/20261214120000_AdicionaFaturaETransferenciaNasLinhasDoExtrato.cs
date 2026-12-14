using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261214120000_AdicionaFaturaETransferenciaNasLinhasDoExtrato")]
    public partial class AdicionaFaturaETransferenciaNasLinhasDoExtrato : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Linhas do extrato que pagaram uma fatura de cartão ou registraram uma transferência entre contas. Todas opcionais (linhas antigas ficam nulas).
            migrationBuilder.AddColumn<Guid>(name: "fatura_cartao_id", table: "extrato_linhas", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "antecipado_id", table: "extrato_linhas", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "fatura_status", table: "extrato_linhas", type: "character varying(20)", maxLength: 20, nullable: true);
            migrationBuilder.AddColumn<decimal>(name: "fatura_valor_pago", table: "extrato_linhas", type: "numeric(12,2)", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "transferencia_grupo_id", table: "extrato_linhas", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "lancamento_data", table: "extrato_linhas", type: "timestamp with time zone", nullable: true);
            migrationBuilder.CreateIndex(name: "i_x_extrato_linhas_transferencia_grupo_id", table: "extrato_linhas", column: "transferencia_grupo_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "i_x_extrato_linhas_transferencia_grupo_id", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "lancamento_data", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "transferencia_grupo_id", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "fatura_valor_pago", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "fatura_status", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "antecipado_id", table: "extrato_linhas");
            migrationBuilder.DropColumn(name: "fatura_cartao_id", table: "extrato_linhas");
        }
    }
}
