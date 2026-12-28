using LojaApi.Data;
using LojaApi.Domain.Chacara;
using LojaApi.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Application.Chacara;

// Painel da chácara: ocupação mês a mês, receita, pendências e próximas reservas.
public class DashboardChacaraService(AppDbContext db)
{
    public async Task<Resultado<object>> ObterAsync(Guid? lojaId, int mesesAFrente, int? ano)
    {
        if (lojaId is null) return Resultado.Ok(new { });

        var agora = DateTime.UtcNow;

        var confirmadas = await db.Reservas
            .Where(r => r.LojaId == lojaId && (r.Status == "confirmada" || r.Status == "confirmada_parcial"))
            .ToListAsync();

        // Reservas "em negociação" — pendentes de pagamento que você marcou pra não expirar
        // sozinha (ExpiraEm == null). Ficam separadas dos confirmados até você de fato confirmar.
        var emNegociacao = await db.Reservas
            .Where(r => r.LojaId == lojaId && r.Status == "pendente_pagamento" && r.ExpiraEm == null)
            .ToListAsync();

        // Totais gerais (todo o histórico de reservas confirmadas, sem filtro de data) — card "todos os anos"
        var geral = new
        {
            totalReservas = confirmadas.Count,
            totalPago = confirmadas.Sum(r => r.ValorPago),
            totalPendente = confirmadas.Sum(r => r.Valor - r.ValorPago),
            totalNegociacao = emNegociacao.Count,
            totalPendenteNegociacao = emNegociacao.Sum(r => r.Valor - r.ValorPago),
        };

        // Anos com movimento (do primeiro ao último, sempre incluindo o atual e o próximo)
        var todasReservas = confirmadas.Concat(emNegociacao).ToList();
        var anoMin = todasReservas.Count > 0 ? Math.Min(todasReservas.Min(r => r.DataInicio.Year), agora.Year) : agora.Year;
        var anoMax = todasReservas.Count > 0 ? Math.Max(todasReservas.Max(r => r.DataFim.Year), agora.Year + 1) : agora.Year + 1;
        var anosDisponiveis = Enumerable.Range(anoMin, anoMax - anoMin + 1).ToList();

        // Quebra mês a mês. Com `ano`: janeiro a dezembro daquele ano. Sem `ano`: a partir do mês atual (comportamento antigo)
        var meses = new List<object>();
        var mesBase = ano.HasValue
            ? new DateTime(ano.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            : new DateTime(agora.Year, agora.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        // Garante que a janela sempre cubra a reserva confirmada (ou em negociação) mais distante
        // no futuro, mesmo que isso ultrapasse os "mesesAFrente" pedidos (ex: reserva de Ano Novo
        // que atravessa a virada do ano, feita com bastante antecedência).
        var totalMeses = ano.HasValue ? 12 : mesesAFrente;
        var todasParaJanela = confirmadas.Concat(emNegociacao).ToList();
        if (!ano.HasValue && todasParaJanela.Count > 0)
        {
            var maxDataFim = todasParaJanela.Max(r => r.DataFim);
            var mesesNecessarios = (maxDataFim.Year - mesBase.Year) * 12 + (maxDataFim.Month - mesBase.Month) + 1;
            totalMeses = Math.Max(totalMeses, Math.Min(mesesNecessarios, 24)); // limite de segurança: 24 meses
        }

        decimal totalPagoMeses = 0, totalPendenteMeses = 0, totalPendenteNegMeses = 0;
        for (int i = 0; i < totalMeses; i++)
        {
            var primeiroDia = mesBase.AddMonths(i);
            var ultimoDia = primeiroDia.AddMonths(1).AddDays(-1);
            var diasNoMes = ultimoDia.Day;

            // O recorte do mês é por DIA (OcupacaoDoMesRegras): quem começa no último dia entra nesse mês
            var reservasDoMes = confirmadas
                .Where(r => OcupacaoDoMesRegras.TocaOMes(r.DataInicio, r.DataFim, primeiroDia))
                .ToList();

            int diasOcupados = 0;
            decimal receita = 0;
            decimal pagoMes = 0;
            decimal pendenteMes = 0;
            foreach (var r in reservasDoMes)
            {
                var diasNesseMes = OcupacaoDoMesRegras.DiasNoMes(r.DataInicio, r.DataFim, primeiroDia);

                diasOcupados += diasNesseMes;
                // Receita, pago e pendente alocados proporcionalmente quando a reserva atravessa a virada do mês
                receita += OcupacaoDoMesRegras.ParteDoValor(r.Valor, r.DataInicio, r.DataFim, primeiroDia);
                pagoMes += OcupacaoDoMesRegras.ParteDoValor(r.ValorPago, r.DataInicio, r.DataFim, primeiroDia);
                pendenteMes += OcupacaoDoMesRegras.ParteDoValor(r.Valor - r.ValorPago, r.DataInicio, r.DataFim, primeiroDia);
            }

            var percentualOcupado = diasNoMes > 0 ? Math.Round((decimal)diasOcupados / diasNoMes * 100, 1) : 0;

            // Mesma lógica de proporção, agora pras reservas em negociação desse mês
            var negociacaoDoMes = emNegociacao
                .Where(r => OcupacaoDoMesRegras.TocaOMes(r.DataInicio, r.DataFim, primeiroDia))
                .ToList();

            int diasOcupadosNegociacao = 0;
            decimal valorNegociacaoMes = 0;
            foreach (var r in negociacaoDoMes)
            {
                var diasNesseMes = OcupacaoDoMesRegras.DiasNoMes(r.DataInicio, r.DataFim, primeiroDia);

                diasOcupadosNegociacao += diasNesseMes;
                valorNegociacaoMes += OcupacaoDoMesRegras.ParteDoValor(r.Valor - r.ValorPago, r.DataInicio, r.DataFim, primeiroDia);
            }

            var percentualNegociacao = diasNoMes > 0 ? Math.Round((decimal)diasOcupadosNegociacao / diasNoMes * 100, 1) : 0;

            totalPagoMeses += pagoMes;
            totalPendenteMeses += pendenteMes;
            totalPendenteNegMeses += valorNegociacaoMes;

            meses.Add(new
            {
                ano = primeiroDia.Year,
                mes = primeiroDia.Month,
                qtdReservas = reservasDoMes.Count,
                diasOcupados,
                diasNoMes,
                percentualOcupado,
                percentualLivre = Math.Round(100 - percentualOcupado - percentualNegociacao, 1),
                receita,
                pago = pagoMes,
                pendente = pendenteMes,
                qtdNegociacao = negociacaoDoMes.Count,
                diasOcupadosNegociacao,
                percentualNegociacao,
                valorNegociacao = valorNegociacaoMes,
            });
        }

        var proximas = confirmadas
            .Where(r => r.DataFim >= agora)
            .OrderBy(r => r.DataInicio)
            .Take(10)
            .Select(r => new { r.Id, r.ClienteNome, r.DataInicio, r.DataFim, r.Pessoas, r.Valor, r.ValorPago, saldoPendente = r.Valor - r.ValorPago })
            .ToList();

        var pendentes = await db.Reservas
            .Where(r => r.LojaId == lojaId && r.Status == "pendente_pagamento" && r.ExpiraEm > agora)
            .OrderBy(r => r.CriadoEm)
            .Select(r => new { r.Id, r.ClienteNome, r.DataInicio, r.DataFim, r.Valor, r.ExpiraEm })
            .ToListAsync();

        var reservasEmNegociacao = emNegociacao
            .OrderBy(r => r.DataInicio)
            .Take(10)
            .Select(r => new { r.Id, r.ClienteNome, r.DataInicio, r.DataFim, r.Pessoas, r.Valor, r.ValorPago, saldoPendente = r.Valor - r.ValorPago })
            .ToList();

        // Totais do período mostrado (o ano escolhido, ou os meses da janela antiga): somam as mesmas partes
        // proporcionais dos meses, então batem com a lista; as quantidades contam reservas que tocam o período
        // (por dia, como nos meses: quem começa no último dia do período também conta)
        var inicioPeriodo = mesBase;
        var depoisDoPeriodo = mesBase.AddMonths(totalMeses);
        var totalReservas = confirmadas.Count(r => r.DataInicio.Date < depoisDoPeriodo && r.DataFim.Date >= inicioPeriodo);
        var totalNegociacao = emNegociacao.Count(r => r.DataInicio.Date < depoisDoPeriodo && r.DataFim.Date >= inicioPeriodo);

        return Resultado.Ok(new
        {
            anoSelecionado = ano,
            anosDisponiveis,
            geral,
            totalReservas,
            totalPago = totalPagoMeses,
            totalPendente = totalPendenteMeses,
            totalNegociacao,
            totalPendenteNegociacao = totalPendenteNegMeses,
            meses,
            proximasReservas = proximas,
            pendentes,
            reservasEmNegociacao,
        });
    }
}
