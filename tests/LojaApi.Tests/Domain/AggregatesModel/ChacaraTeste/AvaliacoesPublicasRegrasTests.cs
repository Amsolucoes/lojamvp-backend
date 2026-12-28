using LojaApi.Domain.Chacara;

namespace LojaApi.Tests.Domain.AggregatesModel.ChacaraTeste;

// Avaliações no site público: nome abreviado (privacidade) e média com 1 casa.
public class AvaliacoesPublicasRegrasTests
{
    [Theory]
    [InlineData("Maria Souza", "Maria S.")]
    [InlineData("João Pedro Alves", "João A.")]            // três nomes: primeiro nome + inicial do último sobrenome
    [InlineData("Ana Paula da Silva Costa", "Ana C.")]
    [InlineData("  maria   souza  ", "maria S.")]          // espaços sobrando
    [InlineData("Maria", "Maria")]                          // nome único: só ele
    [InlineData("  Maria  ", "Maria")]
    [InlineData("ana lima", "ana L.")]                      // a inicial sai em maiúscula
    [InlineData("Maria Émile", "Maria É.")]
    [InlineData("", "Cliente")]
    [InlineData("   ", "Cliente")]
    [InlineData(null, "Cliente")]
    public void Nome_publico_mostra_o_primeiro_nome_e_a_inicial_do_ultimo_sobrenome(string? nome, string esperado) =>
        Assert.Equal(esperado, AvaliacoesPublicasRegras.NomePublico(nome));

    [Theory]
    [InlineData(0, 0, null)]            // sem avaliações
    [InlineData(5, 1, 5.0)]
    [InlineData(9, 2, 4.5)]
    [InlineData(13, 3, 4.3)]            // 4,333… → 4,3
    [InlineData(25, 6, 4.2)]            // 4,1666… → 4,2
    [InlineData(17, 4, 4.3)]            // 4,25 → 4,3 (meio sobe)
    [InlineData(3, 3, 1.0)]
    public void Media_tem_uma_casa_e_e_nula_sem_avaliacoes(int soma, int total, double? esperada) =>
        Assert.Equal(esperada.HasValue ? (decimal)esperada.Value : null, AvaliacoesPublicasRegras.Media(soma, total));

    [Theory]
    [InlineData(1, 20, 1, 20)]
    [InlineData(2, 5, 2, 5)]
    [InlineData(0, 0, 1, 20)]           // inválidos: voltam ao padrão (página 1, 20 por página)
    [InlineData(-3, -1, 1, 20)]
    [InlineData(1, 50, 1, 20)]          // acima de 20: limita a 20
    [InlineData(3, 100, 3, 20)]
    public void Pagina_e_tamanho_ficam_dentro_do_limite(int pagina, int porPagina, int paginaEsperada, int tamanhoEsperado) =>
        Assert.Equal((paginaEsperada, tamanhoEsperado), AvaliacoesPublicasRegras.Paginar(pagina, porPagina));
}
