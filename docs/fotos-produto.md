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

## Pendências

- Produto **excluído logicamente** (inativado) mantém a foto. A exclusão física (`DELETE /api/produtos/{id}`) apaga do R2.
- "Excluir produtos e vendas da loja" (painel admin) e o desfazer da importação de NF-e apagam produtos direto no banco e **não** apagam as fotos do R2.
- O item da venda não guarda foto; o caixa usa a lista/busca de produtos.
