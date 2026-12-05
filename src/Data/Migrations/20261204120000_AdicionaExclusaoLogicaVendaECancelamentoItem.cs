using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    // Exclusão lógica da venda (restaurável) e cancelamento de item dentro da venda.
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261204120000_AdicionaExclusaoLogicaVendaECancelamentoItem")]
    public partial class AdicionaExclusaoLogicaVendaECancelamentoItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "excluida", table: "vendas", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<DateTime>(name: "excluida_em", table: "vendas", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "excluida_por_usuario_id", table: "vendas", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "excluida_por_nome", table: "vendas", type: "character varying(150)", maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<string>(name: "nome_cliente_snapshot", table: "vendas", type: "character varying(150)", maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<string>(name: "motivo_sem_restauracao", table: "vendas", type: "character varying(200)", maxLength: 200, nullable: true);

            migrationBuilder.AddColumn<Guid>(name: "variacao_id", table: "itens_venda", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "codigo_barras", table: "itens_venda", type: "character varying(50)", maxLength: 50, nullable: true);
            migrationBuilder.AddColumn<bool>(name: "cancelado", table: "itens_venda", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<DateTime>(name: "cancelado_em", table: "itens_venda", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "cancelado_por_usuario_id", table: "itens_venda", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "cancelado_por_nome", table: "itens_venda", type: "character varying(150)", maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<decimal>(name: "cancelado_valor", table: "itens_venda", type: "numeric(10,2)", nullable: true);
            migrationBuilder.AddColumn<decimal>(name: "cancelado_desconto", table: "itens_venda", type: "numeric(10,2)", nullable: true);
            migrationBuilder.AddColumn<string>(name: "cancelado_partes", table: "itens_venda", type: "character varying(1000)", maxLength: 1000, nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var coluna in new[] { "excluida", "excluida_em", "excluida_por_usuario_id", "excluida_por_nome", "nome_cliente_snapshot", "motivo_sem_restauracao" })
                migrationBuilder.DropColumn(name: coluna, table: "vendas");
            foreach (var coluna in new[] { "variacao_id", "codigo_barras", "cancelado", "cancelado_em", "cancelado_por_usuario_id", "cancelado_por_nome", "cancelado_valor", "cancelado_desconto", "cancelado_partes" })
                migrationBuilder.DropColumn(name: coluna, table: "itens_venda");
        }
    }
}
