using LojaApi.Application.Produtos;
using LojaApi.Models;
using LojaApi.Tests.Suporte.Falsos;
using Microsoft.Extensions.Logging.Abstractions;

namespace LojaApi.Tests.Application.Services.ProdutosTeste;

// Serviço que apaga as fotos de produtos removidos (R2 + colunas), com repositório e armazenamento de mentira.
public class FotosDeProdutosServiceTests
{
    private readonly RepositorioProdutosFalso _repo = new();
    private readonly ArmazenamentoDeFotosFalso _fotos = new();
    private readonly Guid _loja = Guid.NewGuid();
    private readonly Guid _outraLoja = Guid.NewGuid();

    private FotosDeProdutosService Servico() => new(_repo, _fotos, NullLogger<FotosDeProdutosService>.Instance);

    private Produto ComFoto(Guid? loja = null, bool semFoto = false)
    {
        var l = loja ?? _loja;
        var p = new Produto { LojaId = l, Nome = "P" };
        if (!semFoto)
        {
            p.FotoChave = $"lojas/{l}/produtos/{p.Id}/a-media.webp";
            p.FotoMiniaturaChave = $"lojas/{l}/produtos/{p.Id}/a-mini.webp";
            _fotos.Semear(p.FotoChave);
            _fotos.Semear(p.FotoMiniaturaChave);
        }
        _repo.Produtos.Add(p);
        return p;
    }

    [Fact]
    public async Task Apaga_os_dois_arquivos_e_limpa_as_colunas()
    {
        var p = ComFoto();
        var (chave, mini) = (p.FotoChave!, p.FotoMiniaturaChave!);

        var r = await Servico().RemoverFotosDeProdutosAsync(_loja, [p.Id]);

        Assert.Equal((1, 0), (r.Removidas, r.Falhas));
        Assert.DoesNotContain(chave, _fotos.Objetos.Keys);
        Assert.DoesNotContain(mini, _fotos.Objetos.Keys);
        Assert.Null(p.FotoChave);
        Assert.Null(p.FotoMiniaturaChave);
    }

    [Fact]
    public async Task So_mexe_em_produto_da_loja_informada()
    {
        var meu = ComFoto();
        var alheio = ComFoto(_outraLoja);

        var r = await Servico().RemoverFotosDeProdutosAsync(_loja, [meu.Id, alheio.Id]);

        Assert.Equal(1, r.Removidas);
        Assert.NotNull(alheio.FotoChave);
        Assert.Contains(alheio.FotoChave!, _fotos.Objetos.Keys);
        Assert.Contains(alheio.FotoMiniaturaChave!, _fotos.Objetos.Keys);
    }

    [Fact]
    public async Task Ignora_produto_sem_foto_e_e_idempotente()
    {
        var sem = ComFoto(semFoto: true);
        var com = ComFoto();

        var primeira = await Servico().RemoverFotosDeProdutosAsync(_loja, [sem.Id, com.Id]);
        var segunda = await Servico().RemoverFotosDeProdutosAsync(_loja, [sem.Id, com.Id]);

        Assert.Equal((1, 0), (primeira.Removidas, primeira.Falhas));
        Assert.Equal((0, 0), (segunda.Removidas, segunda.Falhas));
    }

    [Fact]
    public async Task Falha_em_um_produto_nao_derruba_os_outros_e_mantem_as_colunas_dele_para_tentar_de_novo()
    {
        var ruim = ComFoto();
        var bom = ComFoto();
        _fotos.ChavesQueFalhamAoExcluir.Add(ruim.FotoChave!);

        var r = await Servico().RemoverFotosDeProdutosAsync(_loja, [ruim.Id, bom.Id]);

        Assert.Equal((1, 1), (r.Removidas, r.Falhas));
        Assert.Null(bom.FotoChave);
        Assert.NotNull(ruim.FotoChave);   // continua apontando: dá para repetir depois

        _fotos.ChavesQueFalhamAoExcluir.Clear();
        var denovo = await Servico().RemoverFotosDeProdutosAsync(_loja, [ruim.Id]);
        Assert.Equal((1, 0), (denovo.Removidas, denovo.Falhas));
        Assert.Null(ruim.FotoChave);
    }

    [Fact]
    public async Task Nunca_apaga_chave_de_outra_loja_mesmo_que_o_banco_aponte_para_ela()
    {
        var p = ComFoto();
        var deOutra = $"lojas/{_outraLoja}/produtos/{Guid.NewGuid()}/x-media.webp";
        _fotos.Semear(deOutra);
        p.FotoChave = deOutra;

        await Servico().RemoverFotosDeProdutosAsync(_loja, [p.Id]);

        Assert.Contains(deOutra, _fotos.Objetos.Keys);
    }

    [Fact]
    public async Task Armazenamento_desligado_conta_falha_sem_lancar_e_sem_limpar()
    {
        var p = ComFoto();
        _fotos.Disponivel = false;

        var r = await Servico().RemoverFotosDeProdutosAsync(_loja, [p.Id]);

        Assert.Equal((0, 1), (r.Removidas, r.Falhas));
        Assert.NotNull(p.FotoChave);
    }

    [Fact]
    public async Task Ler_e_apagar_separados_servem_para_quando_o_produto_ja_foi_excluido()
    {
        var a = ComFoto();
        var b = ComFoto();

        var lidas = await Servico().LerAsync(_loja, null);   // null = todas da loja
        _repo.Produtos.Clear();                                // as linhas somem antes de apagar os arquivos
        var r = await Servico().ApagarArquivosAsync(_loja, lidas, limparColunas: false);

        Assert.Equal(2, lidas.Count);
        Assert.Equal((2, 0), (r.Removidas, r.Falhas));
        Assert.Empty(_fotos.Objetos);
    }
}
