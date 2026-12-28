using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228120000_AdicionaOcultaNoSiteNaAvaliacaoChacara")]
    public partial class AdicionaOcultaNoSiteNaAvaliacaoChacara : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // O dono pode esconder a avaliação do site público sem apagá-la; as existentes continuam visíveis.
            migrationBuilder.AddColumn<bool>(name: "oculta_no_site", table: "avaliacoes_chacara", type: "boolean", nullable: false, defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "oculta_no_site", table: "avaliacoes_chacara");
        }
    }
}
