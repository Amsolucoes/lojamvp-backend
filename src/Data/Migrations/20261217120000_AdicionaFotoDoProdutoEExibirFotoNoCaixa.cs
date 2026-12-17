using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261217120000_AdicionaFotoDoProdutoEExibirFotoNoCaixa")]
    public partial class AdicionaFotoDoProdutoEExibirFotoNoCaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Foto do produto (uma por produto): chaves do objeto no armazenamento. Nulas = sem foto.
            migrationBuilder.AddColumn<string>(name: "foto_chave", table: "produtos", type: "character varying(300)", maxLength: 300, nullable: true);
            migrationBuilder.AddColumn<string>(name: "foto_miniatura_chave", table: "produtos", type: "character varying(300)", maxLength: 300, nullable: true);

            // A loja liga/desliga a foto na tela do caixa; as lojas existentes começam com ela ligada.
            migrationBuilder.AddColumn<bool>(name: "exibir_foto_no_caixa", table: "lojas", type: "boolean", nullable: false, defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "exibir_foto_no_caixa", table: "lojas");
            migrationBuilder.DropColumn(name: "foto_miniatura_chave", table: "produtos");
            migrationBuilder.DropColumn(name: "foto_chave", table: "produtos");
        }
    }
}
