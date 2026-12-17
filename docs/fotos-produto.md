# Foto do produto (Cloudflare R2)

Cada produto pode ter **uma foto**, guardada no Cloudflare R2 (API compatível com S3, pacote `AWSSDK.S3`, Apache-2.0).
O navegador redimensiona e manda dois arquivos; **o servidor não processa imagem**, só confere e guarda.

## Variáveis de ambiente (Railway → Variables)

| Variável | O que é |
|---|---|
| `R2_ACCOUNT_ID` | ID da conta Cloudflare (o endpoint é `https://{R2_ACCOUNT_ID}.r2.cloudflarestorage.com`) |
| `R2_ACCESS_KEY_ID` | Chave de acesso do token de API do R2 (permissão de leitura e escrita no bucket) |
| `R2_SECRET_ACCESS_KEY` | Segredo desse token |
| `R2_BUCKET` | Nome do bucket |
| `R2_PUBLIC_BASE_URL` | URL pública do bucket (domínio próprio ou `r2.dev`), **sem barra final**; é daqui que o navegador lê as fotos |

Faltando **qualquer uma**, o armazenamento fica "desligado": o sistema funciona normal, `GET /api/loja/situacao` devolve
`fotosProdutoDisponivel: false` e o envio de foto responde **503** `{ "erro": "Armazenamento de fotos não configurado." }`.

## Como as fotos são guardadas

- Chave: `lojas/{lojaId}/produtos/{produtoId}/{guid}-media.webp` e `...-mini.webp`. O `lojaId` vem sempre do token (nunca do cliente).
  O guid é novo a cada envio, então a URL muda e não sobra cache da foto antiga (os objetos saem com `Cache-Control: immutable`).
- No banco: `produtos.foto_chave` e `produtos.foto_miniatura_chave` (nulas = sem foto). Não há tabela nova.
- Regras (Domain `FotoProdutoRegras`): tipo reconhecido **pelos bytes** (JPEG `FF D8 FF`, PNG `89 50 4E 47`, WebP `RIFF....WEBP`), nunca só pelo
  Content-Type; máximo de 2 MB por arquivo.
- Trocar a foto grava as chaves novas, atualiza o produto e só então apaga as antigas. Se algo falhar depois de gravar e antes de salvar
  no banco, o que subiu é apagado. Falha ao apagar objeto vai para o log (`Não foi possível apagar a foto {Chave}`) para limpeza manual.

## Apagar a foto quando o produto sai

Um serviço só (`IFotosDeProdutos` / `FotosDeProdutosService`) lê as chaves **só de produtos da loja informada**, apaga os 2 arquivos de cada um
e, quando o produto ainda existe, limpa as colunas. É idempotente; produto sem foto, inexistente ou de outra loja é ignorado; falha no R2 em um produto
não derruba os outros (log `LojaId`/`ProdutoId` e contagem de falhas; o produto com falha mantém as colunas para tentar de novo).

Nos fluxos que **removem** produto a ordem é: ler as chaves → apagar as linhas do banco → apagar no R2 em **melhor esforço** (se o R2 falhar ou estiver
desligado, a exclusão continua valendo; só vai para o log). Fluxos em lote fazem uma chamada em lote.

| Fluxo | Apaga a foto? |
|---|---|
| `DELETE /api/produtos/{id}` (exclusão física; recusada se já tem venda) | sim |
| "Excluir produtos e vendas" da loja (admin) | sim, de todos os produtos da loja |
| Excluir a loja inteira (admin) | sim |
| Desfazer importação de NF-e | sim, dos produtos que a nota criou e que foram removidos |
| `POST /api/produtos/fotos/remover` | sim (só a foto; o produto fica) |
| **Inativar** (`PUT` do produto ou `status-em-lote` com `ativo=false`) | **não**: o produto continua no cadastro e pode ser reativado |

Não existe exclusão lógica de produto: "excluir" é sempre física, e produto com venda só pode ser inativado. Por isso inativar **não** apaga a foto.

### Contrato: `POST /api/produtos/fotos/remover` (admin/superadmin)
Corpo: `{ "produtoId": "guid|null", "produtoIds": ["guid", ...]|null }` — pode vir só um, só o outro ou os dois (juntados, sem repetir; `Guid.Empty` é descartado).
- 200 `{ "removidas": n, "falhas": n, "ignoradas": n }` (`ignoradas` = pedidos de outra loja, inexistentes ou sem foto)
- 400: nenhum id válido, ou mais de 500 ids · 401 · 403 (operador) · 503 armazenamento não configurado

## Pendências

- Limpeza de **órfãos que já existem** (fotos de produtos removidos antes desta mudança) não foi feita: precisaria listar o bucket por prefixo `lojas/{lojaId}/`.
- O item da venda não guarda foto; o caixa usa a lista/busca de produtos.
