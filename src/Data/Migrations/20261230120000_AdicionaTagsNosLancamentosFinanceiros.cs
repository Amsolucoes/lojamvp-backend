using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261230120000_AdicionaTagsNosLancamentosFinanceiros")]
    public partial class AdicionaTagsNosLancamentosFinanceiros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tags (lista de textos) no lançamento e no modelo do fixo; os que já existem ficam com a lista vazia.
            migrationBuilder.AddColumn<string[]>(name: "tags", table: "lancamentos_financeiros", type: "text[]", nullable: false, defaultValueSql: "'{}'");
            migrationBuilder.AddColumn<string[]>(name: "tags", table: "lancamentos_fixos", type: "text[]", nullable: false, defaultValueSql: "'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "tags", table: "lancamentos_fixos");
            migrationBuilder.DropColumn(name: "tags", table: "lancamentos_financeiros");
        }
    }
}
