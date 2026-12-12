# Observabilidade (etapa 1)

O que existe: **health check**, **logs estruturados por loja** e **erros no Sentry**. Tudo é opcional e barato:
sem as chaves do Sentry, nada é ligado e nada quebra.

## 1. Health check

| Rota | O que faz | Resposta |
|---|---|---|
| `GET /health/live` | O processo está de pé. **Não toca no banco.** | `200 {"status":"ok"}` |
| `GET /health/ready` | Consegue falar com o Postgres (um `SELECT 1`, limite de 3 s). | `200 {"status":"ok"}` ou `503 {"status":"indisponivel"}` |

- Sem login, sem `LojaId`, sem detalhes (nunca devolve string de conexão nem mensagem de erro).
- Se o banco falhar, o motivo (só o tipo da exceção) vai para o log como `Warning`.
- Não aparecem nos logs como requisição normal (ficam em nível `Debug`).
- Limite do banco: variável opcional `HEALTH_READY_TIMEOUT_SEGUNDOS` (1 a 30, padrão 3).

### Apontar o Railway para `/health/ready` (passo manual)

1. Railway → serviço da API → **Settings → Deploy → Healthcheck Path** = `/health/ready`.
2. **Healthcheck Timeout** = `60` (segundos que o Railway espera a API ficar saudável no deploy; as migrations rodam na subida).
3. Confira que a variável **`PORT=8080`** existe no serviço (o container escuta na 8080; o Railway usa `PORT` para testar o healthcheck).
4. Faça um deploy. O Railway só troca para a versão nova depois que `/health/ready` responder 200 — se o deploy novo não conseguir falar com o banco, a versão antiga continua no ar.

> Escolhi **não** criar `railway.json` na raiz: ele passaria a valer no próximo deploy sem ninguém conferir a porta,
> e um healthcheck errado impede o deploy de subir. Se preferir configurar por arquivo, o equivalente é:
> ```json
> { "$schema": "https://railway.com/railway.schema.json",
>   "deploy": { "healthcheckPath": "/health/ready", "healthcheckTimeout": 60 } }
> ```

Conferir à mão: `curl -i https://SUA-API.up.railway.app/health/ready` → `HTTP/2 200` e `{"status":"ok"}`.

## 2. Logs estruturados

Em **produção** a API escreve **uma linha JSON por mensagem** no console (o Railway lê o stdout).
Local/desenvolvimento continua em texto legível. Para forçar: `LOG_FORMATO=json` ou `LOG_FORMATO=texto`.

Toda mensagem escrita durante uma requisição (inclusive as dos handlers e a do `ErrorHandlingMiddleware`) carrega, em `Scopes`:

- `correlationId` — vem do header `X-Correlation-Id` do cliente (se for válido: letras, números e `- _ . :`, até 64) ou é gerado. **Sempre devolvido no header de resposta** `X-Correlation-Id`.
- `lojaId` — a loja do usuário logado (aparece assim que a API descobre a loja, o que acontece no início de quase toda rota autenticada).
- `usuarioId` — id do usuário do token (sem nome nem e-mail).
- Header de resposta `X-Loja-Id` (só em chamadas autenticadas, é a loja do próprio usuário): o front usa para marcar a loja nos erros do Sentry.
- `TraceId` — id de rastreio do ASP.NET (já vem por padrão).

Além disso, cada requisição gera **uma** linha da categoria `LojaApi.Requisicoes`:

```json
{"LogLevel":"Information","Category":"LojaApi.Requisicoes","Message":"HTTP GET api/vendas respondeu 200 em 121ms",
 "State":{"metodo":"GET","rota":"api/vendas","status":200,"duracaoMs":121},
 "Scopes":[…,{"correlationId":"abc-1","lojaId":"9284…","usuarioId":"1278…"}]}
```

- Nível pelo status: **5xx = Error**, **4xx = Warning**, o resto = Information. `/health/*` = Debug.
- `rota` é o **padrão** da rota (`api/vendas/{id:guid}`), não o caminho real. Não se loga corpo, query string, headers, senha, token, CPF/CNPJ nem e-mail.
- Nível por variável de ambiente: `Logging__LogLevel__Default` (padrão em produção: `Warning`). A linha de requisição tem nível próprio: `Logging__LogLevel__LojaApi.Requisicoes` (padrão `Information`; use `Warning` para ver só 4xx/5xx).

### Ler os logs no Railway

Serviço da API → **Observability / Logs** → caixa de filtro (a sintaxe de atributos do Railway pode variar; se `@lojaId:` não achar, cole só o id como texto — ele aparece dentro da linha JSON):

- Tudo de uma loja: `@lojaId:9284902a-ea97-413a-b39a-cf5e9e675566` (ou apenas o id, como texto)
- Uma chamada específica (o id que o front mostra no erro): `abc-1` (o `correlationId`)
- Só erros: `@level:error`
- Só as linhas de requisição: `LojaApi.Requisicoes`

> Dica: no front, quando uma chamada falha, a mensagem mostra "Código de suporte: …". Esse código é o `correlationId`: cole no filtro e veja tudo o que aconteceu.

## 3. Sentry (erros)

Ligado **somente** se existir a variável `SENTRY_DSN`. Sem ela, o SDK nem é inicializado.

### Variáveis (Railway → serviço da API → Variables)

| Variável | Obrigatória? | Para quê |
|---|---|---|
| `SENTRY_DSN` | **Só para ligar** | DSN do projeto .NET no Sentry |
| `SENTRY_ENVIRONMENT` | não | padrão: `RAILWAY_ENVIRONMENT_NAME` ou o ambiente do ASP.NET (`production`) |
| `SENTRY_RELEASE` | não | padrão: `RAILWAY_GIT_COMMIT_SHA` (o Railway já define) |
| `SENTRY_TRACES_SAMPLE_RATE` | não | amostragem de performance, 0 a 1 (padrão `0.05`; `0` desliga) |

### Criar o projeto e ligar

1. Crie conta em sentry.io (plano gratuito) → **Create Project** → plataforma **ASP.NET Core** → nome `loja-api`.
2. Copie o **DSN** (Settings → Client Keys). **Não coloque o DSN no repositório nem no chat.**
3. Railway → Variables → crie `SENTRY_DSN` com o valor → o Railway faz o redeploy.
4. (Frontend) projeto separado **React**; o DSN dele vai na Vercel como `VITE_SENTRY_DSN` (veja o doc do frontend).

### O que vai (e o que não vai) para o Sentry

- Vai: exceções com stack trace, `release` (commit), `environment`, tags **`lojaId`** e **`usuarioId`** e `user.id`.
- `SendDefaultPii = false`; corpo de requisição nunca é enviado; query string, cookies e headers `Authorization`/`Cookie`/`X-Api-Key` são removidos; e-mail e CPF/CNPJ em mensagens viram `[Filtrado]`; campos extras com nome sensível (senha, token, cpf, e-mail…) são mascarados.
- Ignorados (ruído): cancelamento de requisição (`OperationCanceledException`, cliente que fechou a conexão = HTTP 499), requisição malformada (`BadHttpRequestException`), 404 e erros de validação (não são exceções) e a linha "requisição concluída".
- Health check não gera transação de performance; transações e "migalhas" (breadcrumbs) passam pelo mesmo filtro (sem query string, e-mail e CPF mascarados).

### Testar que o Sentry recebe um erro

Não existe endpoint de teste na API (de propósito: nada aberto em produção). Opções:

1. **Pelo Railway (recomendado):** num ambiente de teste/preview, defina `SENTRY_DSN` e provoque qualquer erro 500 real.
2. **Local:** `SENTRY_DSN=<dsn do projeto de teste> dotnet run --project src/Api` e force um erro (por exemplo, derrube o Postgres e chame uma rota autenticada). O evento aparece em *Issues* em segundos, com as tags `lojaId`/`usuarioId`.
3. Para conferir só o filtro (sem rede): `dotnet test tests/LojaApi.Tests --filter "FullyQualifiedName~Observabilidade"`.

## 4. Testes desta etapa

```bash
dotnet test tests/LojaApi.Tests --filter "FullyQualifiedName~Observabilidade"
```

Cobrem: correlation id, nível por status, formato de log, filtro/scrub do Sentry, configuração por variável, prontidão do banco,
`/health/live`, `/health/ready` (200 e 503), header de resposta, CORS, logs com `lojaId`/`usuarioId` e ausência de dados sensíveis.
