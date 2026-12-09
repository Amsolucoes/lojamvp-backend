using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209120000_AdicionaVendasEscolhidasNoPagamentoDaCarteira")]
    public partial class AdicionaVendasEscolhidasNoPagamentoDaCarteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nos pagamentos da carteira: as vendas que o cliente escolheu quitar. Nulo = sem escolha (pagamentos antigos ficam assim).
            migrationBuilder.AddColumn<Guid[]>(name: "vendas_ids", table: "movimentos_carteira", type: "uuid[]", nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "vendas_ids", table: "movimentos_carteira");
        }
    }
}
