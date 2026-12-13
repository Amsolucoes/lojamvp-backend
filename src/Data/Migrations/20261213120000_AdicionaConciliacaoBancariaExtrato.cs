using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261213120000_AdicionaConciliacaoBancariaExtrato")]
    public partial class AdicionaConciliacaoBancariaExtrato : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Importações de extrato OFX (só o resumo do arquivo) e as linhas (movimentações) que esperam o usuário decidir.
            migrationBuilder.CreateTable(
                name: "extrato_importacoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome_arquivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hash_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    periodo_inicio = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    periodo_fim = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    qtd_linhas = table.Column<int>(type: "integer", nullable: false),
                    qtd_novas = table.Column<int>(type: "integer", nullable: false),
                    qtd_duplicadas = table.Column<int>(type: "integer", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_extrato_importacoes", x => x.id);
                    table.ForeignKey(
                        name: "f_k_extrato_importacoes_contas_bancarias_conta_bancaria_id",
                        column: x => x.conta_bancaria_id,
                        principalTable: "contas_bancarias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "i_x_extrato_importacoes_conta_bancaria_id", table: "extrato_importacoes", column: "conta_bancaria_id");
            migrationBuilder.CreateIndex(name: "i_x_extrato_importacoes_loja_id_conta_bancaria_id_criado_em", table: "extrato_importacoes", columns: new[] { "loja_id", "conta_bancaria_id", "criado_em" });

            migrationBuilder.CreateTable(
                name: "extrato_linhas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    importacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fit_id = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    data = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decisao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    lancamento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    conta_anterior_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lancamento_valor = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    lancamento_descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    lancamento_categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decidido_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decidido_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decidido_por_nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_extrato_linhas", x => x.id);
                    table.ForeignKey(
                        name: "f_k_extrato_linhas_extrato_importacoes_importacao_id",
                        column: x => x.importacao_id,
                        principalTable: "extrato_importacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "i_x_extrato_linhas_importacao_id", table: "extrato_linhas", column: "importacao_id");
            migrationBuilder.CreateIndex(name: "i_x_extrato_linhas_lancamento_id", table: "extrato_linhas", column: "lancamento_id");
            migrationBuilder.CreateIndex(name: "i_x_extrato_linhas_loja_id_conta_bancaria_id_fit_id", table: "extrato_linhas", columns: new[] { "loja_id", "conta_bancaria_id", "fit_id" }, unique: true);
            migrationBuilder.CreateIndex(name: "i_x_extrato_linhas_loja_id_conta_bancaria_id_status_data", table: "extrato_linhas", columns: new[] { "loja_id", "conta_bancaria_id", "status", "data" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "extrato_linhas");
            migrationBuilder.DropTable(name: "extrato_importacoes");
        }
    }
}
