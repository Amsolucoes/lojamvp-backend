using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

// Tags dos lançamentos: minúsculas, sem '#', sem espaços nas pontas, sem repetir, até 10 por lançamento e 30 caracteres cada.
public class TagsRegrasTests
{
    [Fact]
    public void Sem_tags_devolve_lista_vazia_sem_erro()
    {
        foreach (var (erro, tags) in new[] { TagsRegras.Normalizar(null), TagsRegras.Normalizar([]) })
        {
            Assert.Null(erro);
            Assert.Empty(tags);
        }
    }

    [Theory]
    [InlineData("Casa", "casa")]
    [InlineData("  Trabalho  ", "trabalho")]
    [InlineData("#viagem", "viagem")]
    [InlineData("##Viagem", "viagem")]
    [InlineData(" # Viagem ", "viagem")]
    [InlineData("ÁGUA", "água")]
    [InlineData("Viagem   Rio  ", "viagem rio")]          // espaços no meio viram um só
    [InlineData("a\tb", "a b")]
    public void Normaliza_para_minuscula_sem_hashtag_e_sem_espacos_sobrando(string entrada, string esperada)
    {
        var (erro, tags) = TagsRegras.Normalizar([entrada]);

        Assert.Null(erro);
        Assert.Equal([esperada], tags);
    }

    [Fact]
    public void Descarta_vazias_e_tira_repetidas_mantendo_a_ordem_da_primeira_aparicao()
    {
        var (erro, tags) = TagsRegras.Normalizar(["Casa", "", "  ", "#", "##", "TRABALHO", "casa", "#Casa", "trabalho", "lazer"]);

        Assert.Null(erro);
        Assert.Equal(["casa", "trabalho", "lazer"], tags);
    }

    [Fact]
    public void Aceita_ate_10_tags_e_recusa_a_11a()
    {
        var dez = Enumerable.Range(1, 10).Select(i => $"tag{i}").ToList();
        var onze = dez.Append("tag11").ToList();

        var (erroDez, tagsDez) = TagsRegras.Normalizar(dez);
        var (erroOnze, tagsOnze) = TagsRegras.Normalizar(onze);

        Assert.Null(erroDez);
        Assert.Equal(dez, tagsDez);
        Assert.Equal("Use no máximo 10 tags por lançamento.", erroOnze);
        Assert.Empty(tagsOnze);
    }

    [Fact]
    public void O_limite_de_10_vale_depois_de_tirar_as_repetidas_e_as_vazias()
    {
        var dezComRepetidas = Enumerable.Range(1, 10).Select(i => $"tag{i}").Concat(["TAG1", "#tag2", "", "  "]).ToList();   // 14 entradas, 10 distintas

        var (erro, tags) = TagsRegras.Normalizar(dezComRepetidas);

        Assert.Null(erro);
        Assert.Equal(10, tags.Count);
    }

    [Fact]
    public void Cada_tag_tem_ate_30_caracteres()
    {
        var trinta = new string('a', 30);
        var trintaEUma = new string('a', 31);

        var (erroOk, tagsOk) = TagsRegras.Normalizar([trinta]);
        Assert.Null(erroOk);
        Assert.Equal([trinta], tagsOk);
        Assert.Equal("Cada tag pode ter até 30 caracteres.", TagsRegras.Normalizar([trintaEUma]).Erro);
        Assert.Equal("Cada tag pode ter até 30 caracteres.", TagsRegras.Normalizar(["#" + trintaEUma]).Erro);   // o '#' não conta
        Assert.Null(TagsRegras.Normalizar(["#" + trinta]).Erro);
    }

    [Fact]
    public void Entrada_nula_dentro_da_lista_e_ignorada()
    {
        var (erro, tags) = TagsRegras.Normalizar(["casa", null!, "lazer"]);

        Assert.Null(erro);
        Assert.Equal(["casa", "lazer"], tags);
    }
}
