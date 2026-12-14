namespace LojaApi.Application.Financeiro;

// Comandos da conciliação bancária (extrato OFX): o que muda dados (cada um tem o seu handler em Application/Handlers/Financeiro).
// LojaId nulo = usuário sem vínculo com loja. Nenhum deles roda sozinho: cada um é um pedido do usuário.

public record ImportarExtratoCommand(Guid? LojaId, Guid ContaBancariaId, string NomeArquivo, byte[] Bytes, Guid? UsuarioId, string? UsuarioNome);
public record ConciliarLinhaExtratoCommand(Guid? LojaId, Guid LinhaId, ConciliarLinhaExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
public record ConciliarLoteExtratoCommand(Guid? LojaId, ConciliarLoteExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
public record CriarLancamentoDoExtratoCommand(Guid? LojaId, Guid LinhaId, CriarLancamentoDoExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
public record MarcarLinhaExtratoJaLancadoCommand(Guid? LojaId, Guid LinhaId, MarcarJaLancadoExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
public record IgnorarLinhaExtratoCommand(Guid? LojaId, Guid LinhaId, Guid? UsuarioId, string? UsuarioNome);
public record DesfazerLinhaExtratoCommand(Guid? LojaId, Guid LinhaId);
public record PagarFaturaDoExtratoCommand(Guid? LojaId, Guid LinhaId, PagarFaturaDoExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
public record RegistrarTransferenciaDoExtratoCommand(Guid? LojaId, Guid LinhaId, TransferenciaDoExtratoRequest Req, Guid? UsuarioId, string? UsuarioNome);
