# Arquitetura do backend

O backend é um **monólito modular**: um único projeto/deploy, organizado em **módulos de negócio**, e cada módulo
em **camadas** (inspiradas em DDD). A meta é que qualquer regra de negócio tenha um lugar óbvio para morar, e que
os controllers sejam só a "porta de entrada" HTTP.

## Estrutura

As pastas são **por camada** e, dentro de cada camada, **uma subpasta por módulo de negócio**. Três camadas são **projetos
próprios** (cada uma com o seu `.csproj`), então o compilador **impede** dependências no sentido errado:

```
src/
  Api/               projeto LojaApi (a API)      <- LojaApi.csproj, Program.cs, appsettings, Controllers/, Infrastructure/, Services/, DTOs/, Middleware/, Utils/, Shared/
  Domain/            projeto LojaApi.Domain       <- só depende do .NET. AggregatesModel/<Modulo>Aggregate (uma pasta por agregado/módulo, como no modelo de domínio da Microsoft).
  Data/              projeto LojaApi.Data         <- AppDbContext, Entities (tabelas do banco) e Migrations. Depende do Domain.
  Application/       projeto LojaApi.Application  <- casos de uso de todos os módulos (veja a tabela em "Estado atual")
                                                     + Resultado<T> e ILojaAtual (Shared).
                                                     Depende do Domain e do Data. Nunca da API.
                                                     Organizada por TIPO e, dentro dele, por módulo (veja abaixo).
  Api/Controllers/<Modulo>/    (projeto da API)  <- SÓ controllers (HTTP)
  Api/Infrastructure/<Modulo>/ (projeto da API)  <- PDF, rotinas em segundo plano, registro do módulo e os adaptadores das portas
  Api/Shared/ , Api/Services/ , Api/DTOs/ , Api/Middleware/ , Api/Utils/   (projeto da API; Services/DTOs são serviços de apoio e DTOs antigos ainda usados: e-mail, Mercado Pago, token, tenant, push, planos e o FinanceiroService, que gera os fixos e roda nas rotinas em segundo plano)
```

Quem depende de quem (seta = "referencia"):

```
LojaApi (API) ──> Application ──> Data ──> Domain
      │               │                       ▲
      └───────────────┴───────────────────────┘      (Domain não referencia ninguém)
```

Namespaces seguem as pastas: `LojaApi.Controllers.<Modulo>`, `LojaApi.Application.<Modulo>`, `LojaApi.Domain.<Modulo>`,
`LojaApi.Infrastructure.<Modulo>`. As entidades antigas ficam na pasta `src/Data/Entities`, mas o namespace delas continua `LojaApi.Models` / `LojaApi.src.Models` (a pasta foi renomeada, o namespace não).

### Como a pasta Application é organizada (por tipo, depois por módulo)
```
Application/
  Dtos/<Modulo>/<Modulo>Dtos.cs            <- o que a API DEVOLVE (records "…Dto"); um arquivo por módulo
  Requests/<Modulo>/<Modulo>Requests.cs    <- o que a API RECEBE no corpo (records "…Request"); um arquivo por módulo
  Interfaces/<Modulo>/I<Nome>.cs           <- repositórios (I<Modulo>Repository) e portas (IProvedorFiscal...); um arquivo por interface
  Services/<Modulo>/<Nome>Service.cs       <- casos de uso (regras de negócio); um arquivo por service (padrão antigo, ainda usado pela maioria dos módulos)
  Commands/<Modulo>/<Modulo>Commands.cs    <- o que MUDA dados (records "…Command"); só nos módulos em Command/Handler
  Queries/<Modulo>/<Modulo>Queries.cs      <- o que só LÊ (records "…Query"); só nos módulos em Command/Handler
  Handlers/<Modulo>/<Nome>Handler.cs       <- um handler por Command/Query (o caso de uso); só nos módulos em Command/Handler
  Shared/Resultado.cs                      <- Resultado<T> (+ Interfaces/Shared/ILojaAtual.cs e Services/Shared/LojaAtualService.cs)
```
- **O nome do tipo termina com o que ele é**: `ClienteDto`, `SalvarClienteRequest`, `ClientesService`, e as interfaces começam com `I`
  (`IClientesRepository`, `IPagamentoOnlineChacara`). Um resultado que uma porta devolve também é DTO (`ResultadoEmissaoFiscalDto`).
- **Namespace por módulo, não por pasta**: tudo de um módulo é `LojaApi.Application.<Modulo>`, em qualquer pasta de tipo
  (quem usa um módulo importa um namespace só). A pasta só organiza os arquivos.
- Ao criar um módulo novo, crie o arquivo dele em cada pasta de tipo (só as que ele precisar).

### Command e Handler (padrão novo: Equipe, Acessorios, Vendas, OrdemServico, Produtos, NfImportacao, Plataforma, Financeiro e Bonificacoes)
Em vez de um service com vários métodos, **cada caso de uso é um Command (ou Query) e um Handler**, sem biblioteca de mediador:

- `Commands/<Modulo>`: records que **mudam** dados (`CriarFuncionarioCommand(LojaId, Req)`); `Queries/<Modulo>`: records que só **leem** (`ResumoComissoesQuery`).
- `Handlers/<Modulo>/<Nome>Handler.cs`: implementa `ICommandHandler<T>` ou `IQueryHandler<T>` (`Interfaces/Shared/IHandlers.cs`), recebe o
  repository pelo construtor e devolve `Resultado<object>`. O nome é sempre `<Mensagem>Handler` (um teste de arquitetura confere).
- O controller recebe o handler que a ação precisa por `[FromServices]` e chama `HandleAsync(new(lojaId, ...))`.
- O registro é automático: `services.AddHandlersDoModulo("<Modulo>")` no `<Modulo>Module` acha todos os handlers do namespace.
- O que dois handlers compartilham fica em uma classe de apoio na mesma pasta (`FuncionarioApoio`). O repository continua igual.
- Consultas pesadas usam Dapper só no lado das Queries, sem mexer nos Commands: o handler depende de uma interface de consultas do Application (`IContasAPagarConsultas`) e o Infrastructure a implementa com SQL direto (`ContasAPagarConsultas`), lendo na mesma conexão e transação do `AppDbContext`. Cada dado é lido de uma vez para todos os cartões (antes, várias consultas do EF por cartão e mês), e as regras (ciclo da fatura, status) continuam em C# no Domain/handler. O JSON fica idêntico ao de antes.

### Portas: como o Application fala com o mundo externo sem depender dele
O Application não pode referenciar a API. O que vem de fora (Mercado Pago, criptografia de segredos, gerador de PDF) entra por
**interface** definida no Application (`Application/Interfaces/Chacara`: `IPagamentoOnlineChacara`, `IProtetorDeSegredos`,
`IGeradorContratoChacara`) e é **implementado na API** (`Infrastructure/Chacara/AdaptadoresChacara.cs`), ligado em `ChacaraModule`.
Os testes trocam o Mercado Pago por um falso exatamente por esse caminho.

### Service x Repository (módulos novos)
Nos módulos migrados a partir de **Ajuda, Clientes, Fiscal, Turmas, Corretora e Equipe** a camada Application separa as duas coisas:

- **Service** (`Application/Services/<Modulo>/<X>Service.cs`) ou, na Equipe, **Handler** (`Application/Handlers/<Modulo>`, veja "Command e Handler"): as regras de negócio e a orquestração. Devolve `Resultado<T>`. **Não usa o `AppDbContext`.**
- **Repository** (interface `I<Modulo>Repository` em `Application/Interfaces/<Modulo>`, implementação EF Core em `Infrastructure/<Modulo>`): só lê e grava,
  com métodos nomeados pelo que fazem (`ObterTurmaAsync`, `CpfJaCadastradoAsync`, `ListarApolicesAsync`...). Sem repository genérico (o EF já é
  um). Expõe `SalvarAsync()` para gravar o que o service alterou. A implementação mora na API (e não no `Data`) porque o Application já
  depende do Data: assim não há referência circular, e é o mesmo caminho das portas acima.
- **Domain** (`Domain/AggregatesModel/<Modulo>Aggregate`): como no modelo de domínio da Microsoft, uma pasta por agregado/módulo com tudo dele junto:
  as entidades com comportamento (`Reserva`), as listas fixas de valores (`StatusReserva`) e as regras e cálculos puros (`CalculadoraPrecoChacara`,
  `EquipeRegras`: calcular, validar, decidir). Sem banco; é onde ficam os testes unitários. Os namespaces continuam `LojaApi.Domain.<Modulo>`
  (a pasta só organiza; o `AppDbContext` depende desse nome). As interfaces de repositório ficam no Application (e não no Domain, como na Microsoft)
  porque devolvem DTOs e o Domain não enxerga o Application.
- **Registro**: `Infrastructure/<Modulo>/<Modulo>Module.cs` (`AddXModule()`), chamado no `Program.cs`.

Ganhos: o service pode ser testado com um repository falso (sem banco) e a regra não se mistura com a consulta. Um teste de arquitetura
(`tests/LojaApi.Tests/Arquitetura/CamadasTests.cs`) **falha** se um service desses módulos voltar a receber o `AppDbContext`, se o Domain
passar a depender de EF/ASP.NET ou se o Application passar a depender da API. Ao migrar um módulo novo, acrescente o nome dele na lista
`ModulosComRepositorio` desse teste. **Chacara e Servicos** (migrados antes) ainda consultam o banco direto no service.

### Migrations (mudou de lugar)
As migrations moram no projeto **Data**. Comandos do EF Core agora precisam dos dois projetos:
```powershell
dotnet ef migrations add NomeDaMigration --project src\Data --startup-project src\Api
dotnet ef database update --project src\Data --startup-project src\Api
```
No Visual Studio (Console do Gerenciador de Pacotes): **Projeto padrão = `LojaApi.Data`** e **Projeto de inicialização = `LojaApi`**.

### Ao criar um projeto novo
Acrescente o `COPY` do `.csproj` dele no `Dockerfile` (o restore em camadas precisa), referencie-o no `src/Api/LojaApi.csproj` e adicione-o à solução (`LojaApi.sln`, na pasta `src`). Cada projeto fica na sua própria pasta de `src/`, então não precisa excluir nada da compilação dos outros.

**Todos os módulos** têm as quatro camadas (Domain, Application, Infrastructure e Controllers): Bonificacoes, Chacara, Carteira, Servicos, Ajuda, Clientes, Fiscal, Turmas, Corretora, Equipe, Acessorios, Vendas, OrdemServico, Produtos, NfImportacao, Plataforma e Financeiro. Nenhum controller usa o `AppDbContext` diretamente. Um módulo novo ganha `Application/{Commands,Queries,Handlers,Interfaces,Dtos,Requests}/<Modulo>` (ou `Services`, no padrão antigo) e `Domain/AggregatesModel/<Modulo>Aggregate`.

> **Cuidado com `Domain`:** o EF Core percorre as entidades em ordem alfabética do nome completo e o nome padrão das chaves
> estrangeiras depende disso. Por isso o `AppDbContext` fixa, para toda entidade em `LojaApi.Domain.*`, o nome da FK como
> `f_k_<tabela>_<tabela principal>_<colunas>` (igual ao que já está no banco). Ao criar um módulo novo, confira com
> `dotnet ef dbcontext script --project src\Data --startup-project src\Api` que o DDL não mudou.
>
> As entidades do Domain **não têm propriedade de navegação para `Loja`** (só `LojaId`): o Domain não enxerga o projeto Data.

## O que vai em cada camada

| Camada | O que tem | Pode depender de | Não pode |
|---|---|---|---|
| **Domain** | Entidades com comportamento (`Reserva.Confirmar`, `ConfiguracaoPrecoChacara.ParcelasMaximas`), constantes de status, cálculos puros (`CalculadoraPrecoChacara`), regras da agenda | só do .NET | banco, HTTP, e-mail, qualquer serviço externo |
| **Application** | Casos de uso: carregam do banco, chamam as regras do Domain, salvam, devolvem `Resultado<T>` | Domain, Data (`AppDbContext`) e as **portas** que ele mesmo define | `ControllerBase`, `IActionResult`, qualquer coisa de HTTP |
| **Infrastructure** | Integrações e detalhes técnicos: PDF (QuestPDF), rotinas (`BackgroundService`), adaptadores das portas | Domain, Application | — |
| **Controllers** | Controllers: leem a requisição, descobrem a loja (`ILojaAtual`), chamam **um** caso de uso, devolvem `ParaResposta(this)` | Application | regra de negócio e acesso direto ao banco |

Regra prática: *se você está escrevendo um `if` de negócio dentro de um controller, ele está no lugar errado.*

## Como uma regra é escrita

Em vez de o controller mudar campos da entidade, a **entidade** decide:

```csharp
// Domain/Reserva.cs
public string? Confirmar(decimal? valorPago, DateTime agora)
{
    if (Status == StatusReserva.Confirmada) return "Esta reserva já está confirmada.";
    ValorPago = valorPago ?? Valor;
    Status = StatusReserva.Confirmada;
    DataConfirmacao = agora;
    return null;
}

// Application/Services/Chacara/ReservasChacaraService.cs
var erro = reserva.Confirmar(req?.ValorPago, DateTime.UtcNow);
if (erro != null) return Resultado.Invalido(erro);
```

- Os métodos de domínio devolvem a **mensagem de erro** (ou `null` se deu certo).
- Use **métodos**, não propriedades, para valores calculados: as entidades são devolvidas direto no JSON de
  algumas rotas, e uma propriedade nova mudaria a resposta da API.
- Consultas reaproveitáveis ficam em `RegrasAgenda` como `Expression<Func<...>>`, para valer também no banco.

## Como criar um novo módulo

1. Crie `src/Domain/AggregatesModel/<Modulo>Aggregate`, `src/Application/{Services,Interfaces,Dtos,Requests}/<Modulo>` e `src/Api/Infrastructure/<Modulo>` (os controllers já estão em `src/Api/Controllers/<Modulo>`).
2. Mova as entidades para `src/Domain/AggregatesModel/<Modulo>Aggregate` (namespace `LojaApi.Domain.<Modulo>`) e atualize os nomes no
   `AppDbContextModelSnapshot.cs`. **Não** altere tabelas/colunas.
3. Para cada controller: crie o serviço de aplicação com a lógica (copie, não reescreva) e deixe o controller fino.
4. Crie `<Modulo>Module.cs` com `AddXModule()` e chame no `Program.cs`.
5. Escreva os testes do módulo (unitários do `Domain` + integração pela API) seguindo `tests/README.md`.
6. Se for uma refatoração, prove que nada mudou com `tools/regressao` (e confira rotas e modelo do banco; veja o README de lá).

## Testes

`tests/LojaApi.Tests` tem testes **unitários** (regras do Domain e services com repository falso, sem banco) e de **integração**
(API de verdade + PostgreSQL, serviços externos trocados por dublês). As pastas espelham os projetos do `src`
(`Domain/AggregatesModel/<Modulo>Teste`, `Application/Services/<Modulo>Teste`, `Application/Handlers/<Modulo>Teste`, `Api/<Modulo>Teste`). Como rodar e como escrever: `tests/README.md`.
Cada módulo migrado deve vir com os seus testes.

## Como uma mudança chega ao ar

Veja `docs/fluxo-de-entrega.md` (branch → PR → teste local → "pode mesclar" → deploy).

## Agente do projeto

`.claude/agents/revisor-testador.md` é um agente do Claude Code que revisa e testa uma mudança antes da entrega
(suíte completa, teste de mutação com `tools/mutacao/mutar.sh`, migration x modelo, checklist de revisão) e devolve
um relatório. Ele não altera código de produção.

## Estado atual

Todo controller mora em `src/Api/Controllers/<Modulo>` e é fino: lê a requisição, descobre a loja e chama um caso de uso (service ou handler).
Todos os módulos já estão em camadas (Domain/Application/Infrastructure). Só **Chacara e Servicos** (migrados antes) ainda
consultam o banco direto no service; os demais usam repository (e, nas consultas pesadas, Dapper).

| Módulo | Controllers | Camadas |
|---|---|---|
| **Chacara** | reservas, site público, preços, horários, períodos, fotos, dados, painel | ✅ Domain/Application/Infrastructure/Controllers + testes |
| **Carteira** | carteira do cliente (fiado) | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |
| **Financeiro** | Em 4 partes (o maior módulo, ~3.600 linhas): **1 ✅ contas bancárias (saldo, ajuste, transferência) e categorias**; **2 ✅ lançamentos (avulso, parcelado, parcelas, pagar em lote (regras em `PagamentoEmLoteRegras`, no Domain: desconto, juros, multa e taxa separados, divisão em contas, parcelas no cartão), editar, excluir, aviso), a receber unificado e fixos**; **3a ✅ cartões (cadastro, compras avulsa/parcelada, fixos do cartão, editar/excluir compra)**; **3b ✅ fatura do cartão (ver, pagamento antecipado, pagar total/parcial/parcelado/desfazer, faturas de referência) e a autocorreção de financiamentos**; **3c ✅ consultas de Contas a Pagar (`GET lancamentos`, `pagar-unificado`, `faturas-do-mes`), com Dapper**; **4a ✅ Planejamento (config, tetos por categoria, metas) e troca de categoria de gastos**; **4b ✅ relatórios (`resumo-mensal`, `balanco-por-categoria`, `balanco-detalhe`, `balanco-comparativo`, `resumo-anual`, `alertas-vencimento`, `cartoes-resumo`) e `GET planejamento`, com Dapper (`IRelatoriosConsultas`)** | ✅ Domain/Application (Command/Query + Handler)/Infrastructure/Controllers + testes. O `FinanceiroService` segue como está (usado pelos fixos, pelos serviços em segundo plano e pelo Equipe) e entra no Application pela porta `IGeradorDeLancamentosFixos` **Conciliação bancária (extrato OFX, CSV ou Excel)**: o usuário baixa o extrato no internet banking e importa em `POST /api/financeiro/extrato/importar` (multipart, até 2 MB e 5.000 movimentações); `ExtratoArquivoParser` descobre pelo conteúdo se é XLSX, OFX ou CSV. CSV e XLSX (o que o app do Santander exporta) são lidos por `ExtratoPlanilhaParser`, também escrito por nós: acha a linha de títulos (Data, Descrição, Valor ou Crédito/Débito), ignora o cabeçalho do banco, junta as linhas da descrição e não traz FITID, então a chave para não duplicar é sempre a derivada (CSV e XLSX do mesmo período dão as mesmas chaves; OFX e planilha do mesmo período NÃO se reconhecem). No XLSX só a primeira planilha é lida, com proteção contra arquivo "bomba" e XML externo. O leitor é próprio (`OfxParser`, no Domain: OFX 1.x SGML e 2.x XML, UTF-8 ou Windows-1252, datas só pelo dia, valor com ponto ou vírgula). As linhas ficam em `extrato_linhas` (status `pendente|conciliada|criada|ignorada`) e a importação em `extrato_importacoes` (só o resumo e o hash; o arquivo não é guardado). Não duplica: índice único (loja, conta, `fit_id`); a chave é o FITID quando o banco manda um confiável (todos presentes, diferentes e com 6+ caracteres) ou uma chave derivada estável (dia + valor + descrição normalizada + ordem das iguais) — `ExtratoRegras.ChavesDasTransacoes`. A sugestão (`ExtratoSugestaoRegras`, pura) compara valor, vencimento (±7 dias), conta e texto, devolve até 3 candidatos com o motivo, avisa "já lançado" e a dica de fatura de cartão/transferência (sem candidatos). **Só sugere**: pagar o lançamento (mesma regra do botão Pagar/Receber, `LancamentoPagamento`, na conta do extrato e na data da linha), criar lançamento, ligar a "já lançado", ignorar e desfazer só acontecem por pedido do usuário (`/api/financeiro/extrato/linhas/...`). Desfazer recusa (409) se o lançamento foi alterado depois. **Pagar fatura e transferência pelo extrato**: uma saída pode pagar a fatura de um cartão (`GET linhas/{id}/fatura` mostra a prévia; `POST linhas/{id}/pagar-fatura` com modo total, parcelado (o valor da linha é a entrada; o resto vira parcelas pela taxa cadastrada no cartão), parte do valor ou antecipação — usa o mesmo `PagarFaturaCommand` da tela de fatura) e virar uma transferência entre contas (`POST linhas/{id}/transferencia`: registra saída+entrada, ou só liga uma transferência já registrada pelo extrato da outra conta, sem contar duas vezes; cada lado liga a uma linha só). Regras puras em `ExtratoCartaoTransferenciaRegras` (cartão sugerido pelo nome, mês da fatura, validação, transferência existente). Desfazer devolve a fatura/transferência ao estado anterior e recusa (409) se mexeram depois. Criar lançamento aceita `data` (o banco pode lançar o débito de sábado na segunda); ela fica em `lancamento_data` para o desfazer reconhecer. O conteúdo do extrato nunca vai para log. Parcelar o saldo rotativo da fatura: `ParcelarSaldoRotativoCommandHandler` + regras puras em `ParcelamentoDoSaldoRegras` (valor da parcela informado pelo banco, sem juros calculados; troca o saldo por N compras parceladas do cartão). |
| **Vendas** | Vendas, Trocas, MovimentosCaixa, OrigensVenda, Relatorios | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes (a venda usa a carteira, que ainda é um service) |
| **Fiscal** | EmissaoFiscal (NFC-e; provedor entra pela porta `IProvedorFiscal`) | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |
| **Produtos** | Produtos (com a foto: `PUT/DELETE /api/produtos/{id}/foto`, no Cloudflare R2 pela porta `IArmazenamentoDeFotos`; veja `docs/fotos-produto.md`), Estoque, Categorias, Marcas, Fornecedores, Etiquetas | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes |
| **NfImportacao** | NfImportacao (importação de NF-e por XML, lançamento manual, edição, histórico e desfazer) | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes |
| **Clientes** | Clientes (cadastro de clientes da loja) | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |
| **Servicos** | Servicos, Agendamentos, Planos, Publico (agendamento online) | ✅ Domain/Application/Infrastructure/Controllers + testes |
| **Equipe** | Funcionarios, Comissoes (o salário fixo entra no Financeiro pela porta `ILancamentoFixoFinanceiro`) | ✅ Domain/Application (Command/Handler + repository, módulo piloto)/Infrastructure/Controllers + testes |
| **Corretora** | Corretora (seguradoras, funil, apólices) | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |
| **Turmas** | Turmas (matrícula, sessões, remarcação; rotina que gera as sessões) | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |
| **OrdemServico** | OrdemServico, Patrimonio | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes (e-mail e PDFs pelas portas `IOrcamentoNotificacao` e `IRelatorioPatrimonioPdf`) |
| **Acessorios** | PedidosAcessorio, ProdutosAcessorio (venda de acessórios da plataforma; Mercado Pago pela porta `IPagamentoOnlineAcessorio`) | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes |
| **Plataforma** | Auth, Cliente (área do assinante), Loja, Perfis, ModulosPreco, Push, Admin (painel do superadmin) e Pagamentos (mensalidade pelo Mercado Pago) | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes |
| **Bonificacoes** | Bonificações (brinde que a loja dá a um cliente: fica registrado no cliente, baixa o estoque com a observação "Bonificação" e entra no relatório de custo; avulso pela tela do cliente ou como item de brinde dentro da venda; só o administrador registra e estorna) | ✅ Domain/Application (Command/Handler + repository)/Infrastructure/Controllers + testes (a venda cria o brinde pelo `IVendasRepository`) |
| **Ajuda** | VideoAjuda, CategoriasVideoAjuda | ✅ Domain/Application (service + repository)/Infrastructure/Controllers + testes |

## Próximos passos sugeridos

A migração para camadas (um PR por módulo, terminando pelo Financeiro) e a separação em projetos (`Domain`, `Data`, `Application` e a API) estão **concluídas**. O que sobra:

1. Levar o padrão repository a Chacara e Servicos, que ainda consultam o banco direto no service (e acrescentar os nomes deles na lista
   `ModulosComRepositorio` do teste de arquitetura).
2. Trazer o `FinanceiroService` (fixos e rotinas em segundo plano) e os demais serviços de apoio de `src/Api/Services` para o Application/Infrastructure, quando valer a pena.

## Observação sobre as migrations

O `HasData` do `AppDbContext` usa `DateTime.UtcNow` e hash de senha aleatório; por isso o EF sempre enxerga
"alterações pendentes no modelo". Isso já era assim antes da modularização e não afeta o funcionamento (as
migrations são aplicadas pelos arquivos). Vale corrigir com valores fixos antes de voltar a usar
`dotnet ef migrations add`.

## Kit promocional (módulo Produtos)
Produto com `TipoVenda = "kit"` agrupa outros produtos com um preço fixo. Regras puras em `Domain/AggregatesModel/ProdutosAggregate/KitsRegras.cs`.
- **Composição:** tabela `kit_itens` (kit, item, quantidade, ordem). Mínimo 2 linhas (o mesmo produto pode repetir), quantidade inteira, sem kit dentro de kit, sem o próprio kit, só produtos ativos, da mesma loja e sem variações (tamanho/cor).
- **Sem estoque próprio:** `Produto.Estoque` do kit fica sempre 0. O estoque exibido é virtual (quantos kits dá para montar). Ajuste de estoque, variações, bonificação, troca, NF e peça de ordem de serviço recusam kit.
- **Venda:** o kit vai no `ItemVenda` com o preço do kit; cada item dele é baixado (um `MovimentoEstoque` por produto). A demanda soma kits e itens avulsos do mesmo produto na venda. O que cada kit baixou fica em `itens_venda_kit_componentes`, e é isso que a exclusão da venda devolve (mesmo que o kit tenha mudado depois).
- **Custo:** `PrecoCusto` do kit é a soma do custo dos itens, recalculada ao salvar o kit e quando o custo de um item muda (edição e preços em lote). Mudança de custo por NF ainda não recalcula os kits.
- **Proteções:** item de kit não pode ser excluído (FK Restrict) nem inativado enquanto o kit estiver ativo; produto com variações ou já vendido não vira kit.

## Vendas: exclusão lógica, restaurar e cancelar só um item (módulo Vendas)
- **Excluir venda é lógico:** a venda ganha `Excluida` (+ `ExcluidaEm`, `ExcluidaPorUsuarioId/Nome`, `NomeClienteSnapshot`) e continua gravada com itens, formas de pagamento e cliente. Um filtro global do EF (`HasQueryFilter` em `Venda`, `ItemVenda`, `ItemVendaKitComponente` e `EmissaoFiscal`) tira a venda excluída de **todas** as consultas (caixa, relatórios, dashboard, carteira, clientes, fiscal, comissões). Só "Vendas excluídas", o restaurar e a exclusão/backup da loja usam `IgnoreQueryFilters()`. Código novo que precisar enxergar venda excluída deve fazer o mesmo, de propósito.
- **Estorno na exclusão** (igual a antes): estoque (variação, kit, brinde), agendamento, uso de plano, crédito de loja, carteira e comissão pendente. A venda que pagava agendamento ou usou plano é excluída normalmente mas **não pode ser restaurada** (`MotivoSemRestauracao`).
- **Cancelar só um item** (`ItemVenda.Cancelado`, `CanceladoEm`, `CanceladoPorUsuarioId/Nome`): o item continua na venda, mas sai de `Total`, `Desconto` (parte proporcional) e `TotalFinal`, do caixa, dos relatórios e da comissão; o estoque volta. **Regra do caixa** (`CancelamentoDeItemRegras`, no Domain): o valor líquido do item sai 1º da **carteira** do cliente (só até o que ele ainda deve), depois das **formas de pagamento da última para a primeira** (a que zera sai da lista; `FormasPagamento` vira `[]` se todas zerarem), e por último devolve **crédito de loja**. O que saiu de cada lugar fica em `CanceladoPartes`, e é isso que o desfazer repõe.
- **Desfazer/restaurar** refaz estoque (com conferência de estoque suficiente), caixa, carteira (respeita o limite), crédito e comissão. Produto excluído e recriado é religado pelo **código de barras** ou, sem código, pelo **nome**; se não existir, o motivo aparece em "Vendas excluídas".
- **Carteira — receber escolhendo as compras:** o pagamento pode guardar `VendasIds` (coluna `vendas_ids`, `uuid[]`, nula nos pagamentos antigos e quando o cliente não escolhe). `RegrasCarteira.AlocarPagamentos` abate primeiro as compras escolhidas (da mais antiga para a mais nova) e, se sobrar valor, o resto segue as mais antigas — assim o saldo sempre fecha. O recebimento é recusado se uma escolhida não está em aberto ou se o valor passa do que falta nelas. Excluir uma venda escolhida num recebimento é bloqueado até desfazer o recebimento. **Limitação conhecida:** cancelar só um item de uma venda escolhida reduz a compra e o excedente do pagamento segue as mais antigas (o saldo continua certo).
- **Camadas:** `VendaGestaoService` (Application) concentra excluir/restaurar/cancelar/desfazer; cada método **confere tudo antes de mexer** (assim o lote, que salva venda a venda, nunca deixa alteração pela metade). `ProdutoTemVendas` ignora venda excluída e item cancelado: é o que libera excluir o produto depois de resolver as vendas.
- **Endpoints** (admin): `GET vendas/excluidas`, `GET vendas/por-produto/{id}`, `POST vendas/{id}/restaurar`, `POST vendas/{id}/itens/{item}/cancelar|restaurar`, `POST vendas/lote/excluir|cancelar-item`. O `DELETE vendas/{id}` mantém a regra "só do mês atual"; cancelar item e o lote não têm essa trava (dá para desfazer e fica registrado quem e quando).
