using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261230140000_AdicionaTagsNasComprasDoCartao")]
    public partial class AdicionaTagsNasComprasDoCartao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tags (lista de textos) nas compras do cartão e no modelo do fixo do cartão; as que já existem ficam com a lista vazia.
            migrationBuilder.AddColumn<string[]>(name: "tags", table: "lancamentos_cartao", type: "text[]", nullable: false, defaultValueSql: "'{}'");
            migrationBuilder.AddColumn<string[]>(name: "tags", table: "cartao_lancamentos_fixos", type: "text[]", nullable: false, defaultValueSql: "'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "tags", table: "cartao_lancamentos_fixos");
            migrationBuilder.DropColumn(name: "tags", table: "lancamentos_cartao");
        }
    }
}
