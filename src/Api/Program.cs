using LojaApi.Data;
using Microsoft.EntityFrameworkCore.Diagnostics;
using LojaApi.Infrastructure.Bonificacoes;
using LojaApi.Infrastructure.Carteira;
using LojaApi.Infrastructure.Acessorios;
using LojaApi.Infrastructure.Vendas;
using LojaApi.Infrastructure.OrdemServico;
using LojaApi.Infrastructure.Financeiro;
using LojaApi.Infrastructure.NfImportacao;
using LojaApi.Infrastructure.Plataforma;
using LojaApi.Infrastructure.Produtos;
using LojaApi.Infrastructure.Ajuda;
using LojaApi.Infrastructure.Chacara;
using LojaApi.Infrastructure.Clientes;
using LojaApi.Infrastructure.Corretora;
using LojaApi.Infrastructure.Equipe;
using LojaApi.Infrastructure.Fiscal;
using LojaApi.Infrastructure.Turmas;
using LojaApi.Infrastructure.Servicos;
using LojaApi.Shared;
using LojaApi.Observabilidade;
using LojaApi.Services;
using LojaApi.src.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Resend;
using System.Text;

internal class Program
{
    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // ── Logs: JSON no console em produção (o Railway lê o stdout); texto legível no desenvolvimento ──
        if (FormatoDeLog.UsarJson(builder.Environment.EnvironmentName, builder.Configuration["LOG_FORMATO"]))
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole(o =>
            {
                o.IncludeScopes = true;
                o.UseUtcTimestamp = true;
                o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
            });
        }
        else
        {
            builder.Logging.AddSimpleConsole(o => o.IncludeScopes = true);
        }

        // ── Sentry (opcional): só liga com SENTRY_DSN; sem ela nada é inicializado ──
        if (ConfiguracaoSentry.Dsn(builder.Configuration) is not null)
            builder.WebHost.UseSentry(o => ConfiguracaoSentry.Aplicar(o, builder.Configuration, builder.Environment.EnvironmentName));

        // ── Banco de dados ────────────────────────────────────────────────
        builder.Services.AddDbContext<AppDbContext>(opt => opt
            .UseNpgsql(builder.Configuration.GetConnectionString("Default"))
            // O EF Core 9+ recusa Migrate() quando o modelo difere do snapshot. Aqui o seed (HasData) usa DateTime.UtcNow e
            // BCrypt (valores novos a cada execução), então o modelo "muda" sempre. Ignorar mantém o comportamento do EF 8.
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        // ── JWT ───────────────────────────────────────────────────────────
        var jwtSecret = builder.Configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret não configurado.");

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opt =>
            {
                opt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
                    ValidateIssuer = true,
                    ValidIssuer = builder.Configuration["Jwt:Issuer"],
                    ValidateAudience = true,
                    ValidAudience = builder.Configuration["Jwt:Audience"],
                    ClockSkew = TimeSpan.Zero,
                };
            });

        builder.Services.AddAuthorization();
        builder.Services.AddScoped<TokenService>();
        builder.Services.AddScoped<TenantService>();
        builder.Services.AddScoped<MercadoPagoService>();
        builder.Services.AddScoped<PlanosService>();
        builder.Services.AddScoped<FinanceiroService>();
        builder.Services.AddScoped<AlertaEmailService>();
        builder.Services.AddScoped<ComunicadoEmailService>();
        // Cobrança automática por e-mail (Pix) das mensalidades vencidas — 09:00 de Brasília
        builder.Services.AddScoped<CobrancaEmailService>();
        builder.Services.AddHostedService<CobrancaEmailRotinaService>();
        builder.Services.AddHostedService<BloqueioAutomaticoService>();
        builder.Services.AddSharedKernel();
        builder.Services.AddScoped<ContextoRequisicao>();
        builder.Services.AddScoped<IVerificadorProntidao, VerificadorProntidaoPostgres>();
        // Módulo Chácara (reservas, preços, site público): serviços e rotina horária
        builder.Services.AddChacaraModule();
        builder.Services.AddCarteiraModule();
        builder.Services.AddBonificacoesModule();
        builder.Services.AddServicosModule();
        builder.Services.AddAcessoriosModule();
        builder.Services.AddVendasModule();
        builder.Services.AddOrdemServicoModule();
        builder.Services.AddProdutosModule();
        builder.Services.AddNfImportacaoModule();
        builder.Services.AddPlataformaModule();
        builder.Services.AddFinanceiroModule();
        builder.Services.AddAjudaModule();
        builder.Services.AddClientesModule();
        builder.Services.AddFiscalModule();
        builder.Services.AddTurmasModule();
        builder.Services.AddCorretoraModule();
        builder.Services.AddEquipeModule();
        // Avisos push de contas a pagar que vencem hoje (07:00 de Brasília)
        builder.Services.AddSingleton<PushService>();
        builder.Services.AddHostedService<AvisosVencimentoService>();
        builder.Services.AddHttpClient();

        // ── Controllers + Swagger ─────────────────────────────────────────
        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "Loja API", Version = "v1" });
            // Nome completo (com namespace) como id do schema: tipos de módulos diferentes têm o mesmo nome
            // (ex.: SalvarCategoriaRequest em Ajuda e em Plataforma) e o Swagger quebra com id repetido.
            Func<Type, string> idDoSchema = null!;
            idDoSchema = t => t.IsGenericType
                ? t.Name[..t.Name.IndexOf('`')] + "Of" + string.Join("And", t.GetGenericArguments().Select(idDoSchema))
                : t.FullName!.Replace('+', '.');
            c.CustomSchemaIds(idDoSchema);
            c.OperationFilter<LojaApi.src.Utils.FileUploadOperationFilter>();
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                In = ParameterLocation.Header,
                Description = "Informe o token JWT: Bearer {token}",
            });
            c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
            });
        });

        // ── CORS — libera o frontend ──────────────────────────────────────
        builder.Services.AddCors(opt => opt.AddDefaultPolicy(p =>
        {
            var origins = (builder.Configuration["AllowedOrigins"] ?? "http://localhost:5173")
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            p.WithOrigins(origins)
             .AllowAnyHeader()
             .AllowAnyMethod()
             .WithExposedHeaders(CorrelationId.Cabecalho, RequisicaoLogMiddleware.CabecalhoLoja);   // o front lê o id (suporte) e a loja (tag do Sentry)
        }));

        builder.Services.AddResend(o =>
        {
            o.ApiToken = Environment.GetEnvironmentVariable("RESEND_APITOKEN") ?? "";
        });

        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        var app = builder.Build();

        // ── Migrations automáticas na inicialização ───────────────────────
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.Migrate();
        }

        // ── Middleware ────────────────────────────────────────────────────
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseMiddleware<RequisicaoLogMiddleware>();   // primeiro: correlationId + escopo de log + "requisição concluída"
        app.UseHttpsRedirection();
        app.UseCors();
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapSaude();   // /health/live e /health/ready (anônimos, sem loja)

        app.Run();
    }
}