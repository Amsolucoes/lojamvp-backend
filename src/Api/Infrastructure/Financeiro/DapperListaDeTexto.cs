using System.Data;
using Dapper;

namespace LojaApi.Infrastructure.Financeiro;

// O Postgres entrega uma coluna text[] ao Dapper como System.Array, que não casa com o "string[] Tags" dos DTOs das consultas (Contas a Pagar,
// relatórios, faturas). Este tratador faz a ponte. É registrado uma vez, na subida do módulo, para valer em todas as consultas com Dapper.
internal sealed class DapperListaDeTexto : SqlMapper.TypeHandler<string[]>
{
    public static void Registrar() => SqlMapper.AddTypeHandler(new DapperListaDeTexto());

    public override string[] Parse(object value) => value is string[] lista ? lista : [];

    public override void SetValue(IDbDataParameter parameter, string[]? value) => parameter.Value = value ?? [];
}
