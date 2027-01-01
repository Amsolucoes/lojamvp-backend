using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20270101120000_AdicionaCorNoCartaoDeCredito")]
    public partial class AdicionaCorNoCartaoDeCredito : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Cor do cartão no app ("#RRGGBB"); nula = automática. Coluna opcional: os cartões existentes ficam como estão.
            migrationBuilder.AddColumn<string>(name: "cor", table: "cartoes_credito", type: "character varying(9)", maxLength: 9, nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "cor", table: "cartoes_credito");
        }
    }
}
