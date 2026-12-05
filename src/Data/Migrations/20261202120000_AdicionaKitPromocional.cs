using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202120000_AdicionaKitPromocional")]
    public partial class AdicionaKitPromocional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Composição do kit: o kit leva os itens junto na exclusão; um produto que é item de kit não pode ser excluído (Restrict)
            migrationBuilder.CreateTable(
                name: "kit_itens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    componente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantidade = table.Column<decimal>(type: "numeric(10,3)", nullable: false),
                    ordem = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_kit_itens", x => x.id);
                    table.ForeignKey(name: "f_k_kit_itens__produtos_componente_id", column: x => x.componente_id, principalTable: "produtos", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "f_k_kit_itens__produtos_kit_id", column: x => x.kit_id, principalTable: "produtos", principalColumn: "id", onDelete: ReferentialAction.Cascade);
                });

            // O que a venda de cada kit baixou do estoque (para o estorno devolver exatamente isso)
            migrationBuilder.CreateTable(
                name: "itens_venda_kit_componentes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_venda_id = table.Column<Guid>(type: "uuid", nullable: false),
                    produto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nome_produto = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    quantidade = table.Column<decimal>(type: "numeric(10,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_itens_venda_kit_componentes", x => x.id);
                    table.ForeignKey(name: "f_k_itens_venda_kit_componentes__produtos_produto_id", column: x => x.produto_id, principalTable: "produtos", principalColumn: "id", onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(name: "f_k_itens_venda_kit_componentes_itens_venda_item_venda_id", column: x => x.item_venda_id, principalTable: "itens_venda", principalColumn: "id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "i_x_kit_itens_componente_id", table: "kit_itens", column: "componente_id");
            migrationBuilder.CreateIndex(name: "i_x_kit_itens_kit_id", table: "kit_itens", column: "kit_id");
            migrationBuilder.CreateIndex(name: "i_x_itens_venda_kit_componentes_item_venda_id", table: "itens_venda_kit_componentes", column: "item_venda_id");
            migrationBuilder.CreateIndex(name: "i_x_itens_venda_kit_componentes_produto_id", table: "itens_venda_kit_componentes", column: "produto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "itens_venda_kit_componentes");
            migrationBuilder.DropTable(name: "kit_itens");
        }
    }
}
