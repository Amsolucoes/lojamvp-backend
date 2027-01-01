using System;
using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LojaApi.src.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20270101130000_AdicionaConfirmacaoDeEmail")]
    public partial class AdicionaConfirmacaoDeEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(name: "email_confirmado_em", table: "usuarios", type: "timestamp with time zone", nullable: true);

            // Quem já existe não pode ser barrado: todos os usuários atuais saem com o e-mail confirmado (só os cadastros novos precisam confirmar)
            migrationBuilder.Sql("UPDATE usuarios SET email_confirmado_em = now() WHERE email_confirmado_em IS NULL;");

            migrationBuilder.CreateTable(
                name: "confirmacoes_email",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    usado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    invalidado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_confirmacoes_email", x => x.id);
                    table.ForeignKey(
                        name: "f_k_confirmacoes_email__usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "i_x_confirmacoes_email_token_hash", table: "confirmacoes_email", column: "token_hash", unique: true);
            migrationBuilder.CreateIndex(name: "i_x_confirmacoes_email_usuario_id_criado_em", table: "confirmacoes_email", columns: new[] { "usuario_id", "criado_em" });
            migrationBuilder.CreateIndex(name: "i_x_confirmacoes_email_ip_criado_em", table: "confirmacoes_email", columns: new[] { "ip", "criado_em" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "confirmacoes_email");
            migrationBuilder.DropColumn(name: "email_confirmado_em", table: "usuarios");
        }
    }
}
