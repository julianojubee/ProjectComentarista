using System.Security.Cryptography;
using System.Text;
using ControleFutebolWeb.Authorization;
using ControleFutebolWeb.Converters; // ← importa o converter
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Filters;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

internal class Program
{
    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Não divulga "Kestrel" no header Server (reduz fingerprinting).
        builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

        // Register code pages provider so encodings like "windows-1252" are supported
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        // Conexão com PostgreSQL
        builder.Services.AddDbContext<FutebolContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
                   .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));


        // 🔹 Aqui você adiciona o converter globalmente
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.Password.RequiredLength = 8;
            options.Password.RequiredUniqueChars = 4;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            options.Lockout.AllowedForNewUsers = true;
            // false porque o UserValidator padrão, com RequireUniqueEmail=true, também
            // rejeita e-mail vazio (não dá pra tornar o e-mail opcional só com essa
            // flag) — a checagem de formato/unicidade quando o e-mail É informado fica
            // por conta do EmailOpcionalValidator abaixo.
            options.User.RequireUniqueEmail = false;
        })
        .AddEntityFrameworkStores<FutebolContext>()
        .AddDefaultTokenProviders()
        .AddUserValidator<EmailOpcionalValidator>();

        // Autenticação por token (JWT), usada pela API (Controllers/Api) que o app
        // Android consome. Convive com o cookie da Identity, que continua sendo o
        // esquema padrão para as rotas MVC/Razor existentes.
        var jwtKey = builder.Configuration["Jwt:Key"];
        if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(jwtKey))
            throw new InvalidOperationException("Jwt:Key não configurada (defina via user-secrets/env Jwt__Key).");
        var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ControleFutebolWeb";
        var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ControleFutebolWebApi";

        builder.Services.AddAuthentication()
            .AddJwtBearer("Bearer", options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtIssuer,
                    ValidAudience = jwtAudience,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(jwtKey) ? "chave-de-desenvolvimento-apenas-para-testes-locais" : jwtKey))
                };
            });

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("Admin", policy =>
                policy.AddRequirements(new AdminRequirement()));
            // Escrever no blog: admin ou usuário com a flag EhAutorBlog.
            options.AddPolicy("BlogEscrever", policy =>
                policy.AddRequirements(new BlogAutorRequirement()));
        });
        builder.Services.AddScoped<IAuthorizationHandler, AdminHandler>();
        builder.Services.AddScoped<IAuthorizationHandler, BlogAutorHandler>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<PermissaoAdmin>();
        builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
        builder.Services.AddScoped<RelatoriosService>();
        builder.Services.AddScoped<PerfilJogadorService>();
        builder.Services.AddScoped<ParceriasJogadorService>();
        builder.Services.AddScoped<InfosService>();
        builder.Services.AddScoped<FutebolPeloMundoService>();
        builder.Services.AddScoped<SimilaridadeJogadorService>();
        builder.Services.AddScoped<NotaFuncaoService>();
        builder.Services.AddScoped<DiretorEsportivoService>();
        builder.Services.AddScoped<ObservadosService>();
        builder.Services.AddScoped<RatingAutomaticoService>();
        builder.Services.AddScoped<TransmissaoJogoService>();
        builder.Services.AddScoped<PainelJogoService>();
        builder.Services.AddScoped<MomentumJogoService>();
        builder.Services.AddScoped<CraqueDaPartidaService>();
        builder.Services.AddScoped<MarcacaoVideoService>();
        builder.Services.AddScoped<AnaliseVideoJogadaService>();
        // Números do tooltip ℹ do jogador — tela de análise e campo do Match Up.
        builder.Services.AddScoped<TooltipJogadorService>();
        // Simulador de tabela — tela logada (/Simulador) e pública (/creators/simulador).
        builder.Services.AddScoped<SimuladorService>();
        // Campeonatos próprios do usuário (painel, geração de rodadas, chaveamento).
        builder.Services.AddScoped<CampeonatoService>();
        // Contador das páginas públicas de /creators (lido em /Admin/Acessos).
        // O cache de visitantes é singleton: a marca "já vi este visitante hoje"
        // precisa valer entre requisições.
        builder.Services.AddSingleton<VisitantesDoDiaCache>();
        builder.Services.AddScoped<AcessoPublicoService>();
        builder.Services.AddScoped<ControleFutebolWeb.Filters.AcessoPublicoFilter>();
        builder.Services.AddSingleton<CatalogoLigasApi>();

        builder.Services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/Login";
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.SlidingExpiration = true;

            // Endurecimento do cookie de sessão.
            options.Cookie.HttpOnly = true;                       // inacessível ao JS (mitiga XSS roubando sessão)
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always; // só trafega via HTTPS
            options.Cookie.SameSite = SameSiteMode.Lax;           // mitiga CSRF em navegação cross-site
            options.Cookie.Name = "__Host-Comentarista.Auth";    // prefixo __Host- amarra o cookie a host+HTTPS+path=/
        });

        // Antiforgery: além do token em formulário, aceita o token via header
        // (usado pelas chamadas fetch/AJAX) — ver wrapper em site.js.
        builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");

        builder.Services.AddControllersWithViews(options =>
        {
            // Exige autenticação em todos os controllers por padrão
            options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter());
            // Valida antiforgery em TODOS os POST/PUT/DELETE/PATCH por padrão (anti-CSRF).
            options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
            // Registra o último acesso do usuário autenticado (painel de "usuários online").
            options.Filters.Add(typeof(AtividadeUsuarioFilter));
            // Bloqueia usuários inadimplentes (controle manual de pagamentos em /Pagamentos).
            options.Filters.Add(typeof(AssinaturaFilter));
            // Binding de double/float/decimal aceita "10,5" e "10.5" como decimal,
            // independente da cultura do servidor (ver NumeroFlexivelModelBinder).
            options.ModelBinderProviders.Insert(0, new ControleFutebolWeb.ModelBinders.NumeroFlexivelModelBinderProvider());
        })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new NullableLongConverter());
            });

        builder.Services.AddHttpClient<ApiFootballDataService>();
        builder.Services.AddHttpClient<ApiFootballService>();
        builder.Services.AddHttpClient<FutnatvService>();
        builder.Services.AddHttpClient<EspnEstatisticasService>();
        builder.Services.AddHttpClient<EspnNbaService>();
        builder.Services.AddScoped<TransmissaoNbaService>();
        builder.Services.AddScoped<EspnEscalacaoService>();
        builder.Services.AddScoped<EspnEventosService>();
        // Terceira fonte de estatística, para o que nem a api-football nem a ESPN têm
        // (a liga do Catar é o caso que motivou) — ver FotMobService.
        builder.Services.AddHttpClient<FotMobService>();
        builder.Services.AddScoped<FotMobEscalacaoService>();
        // Lances do FotMob e a conferência deles contra a reimportação da api-football,
        // usada pelo ciclo de jogos ao vivo e pelo botão "Reimportar dados".
        builder.Services.AddScoped<FotMobEventosService>();
        builder.Services.AddScoped<ComplementoFotMobService>();
        // Escalação dos lados que a api-football não trouxe: FotMob, depois ESPN.
        builder.Services.AddScoped<EscalacaoAlternativaService>();
        // Estatísticas avançadas do jogador, buscadas só quando o usuário clica.
        builder.Services.AddScoped<FotMobPerfilService>();
        builder.Services.AddScoped<ApiFootballPerfilService>();
        builder.Services.AddScoped<FotMobCadastroService>();
        // Fonte única das competições que só a FIFA publica (Mundial Sub-20 Feminino e
        // companhia): a api-football não tem a liga e a ESPN não cataloga — ver FifaService.
        builder.Services.AddHttpClient<FifaService>();
        builder.Services.AddScoped<FifaEscalacaoService>();
        builder.Services.AddScoped<FifaEventosService>();
        builder.Services.AddScoped<FifaEstatisticasService>();
        // Jogos com LinkDetalhes "flashscore:" (Paulistão Feminino): o "Reimportar dados"
        // busca placar, lances e estatísticas no Flashscore — ver FlashscoreService.
        builder.Services.AddHttpClient<FlashscoreService>();
        // Escalação e substituições pela súmula da Federação Paulista (PDF), nos
        // torneios paulistas que só o Flashscore cobre — ver FpfSumulaService.
        builder.Services.AddHttpClient<FpfSumulaService>();
        // A raspagem do ogol.com.br (Brasileirão Feminino) NÃO é registrada aqui: a
        // fonte está desativada — ver o cabeçalho de OgolService para o porquê e para o
        // que é preciso religar.
        builder.Services.AddHttpClient("MediaProxy", c =>
        {
            c.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
            c.Timeout = TimeSpan.FromSeconds(10);
        });
        builder.Services.AddMemoryCache(o =>
        {
            // ~128 MB de imagens em cache (Size = bytes da imagem)
            o.SizeLimit = 128L * 1024 * 1024;
        });
        // Health check em /health — usado pelo deploy.ps1 (verificação pós-deploy)
        // e disponível para monitoramento externo (nginx/uptime).
        builder.Services.AddHealthChecks()
            .AddCheck<BancoDadosHealthCheck>("banco_de_dados");

        builder.Services.AddSingleton<DesempenhoTemporadaService>();
        builder.Services.AddSingleton<ServicoMonitor>();
        builder.Services.AddSingleton<AtualizarJogadoresSemDataService>();
        builder.Services.AddHostedService(sp =>
            sp.GetRequiredService<AtualizarJogadoresSemDataService>());
        builder.Services.AddSingleton<AtualizarTransmissoesService>();
        builder.Services.AddHostedService(sp =>
            sp.GetRequiredService<AtualizarTransmissoesService>());
        builder.Services.AddSingleton<AtualizarJogosAoVivoService>();
        builder.Services.AddHostedService(sp =>
            sp.GetRequiredService<AtualizarJogosAoVivoService>());
        builder.Services.AddSingleton<GerarCuriosidadesService>();
        builder.Services.AddHostedService(sp =>
            sp.GetRequiredService<GerarCuriosidadesService>());
        // Cartões oficiais (CA/CV) da tabela da CBF para o desempate — ver CartoesOficiaisCbfService.
        builder.Services.AddHttpClient<CartoesOficiaisCbfService>(c => c.Timeout = TimeSpan.FromSeconds(30));
        builder.Services.AddSingleton<AtualizarCartoesOficiaisService>();
        builder.Services.AddHostedService(sp =>
            sp.GetRequiredService<AtualizarCartoesOficiaisService>());
        //builder.Services.AddHostedService<AtualizacaoJogosService>();
        //builder.Services.AddHostedService<AtualizarCopaSulAmericanaService>();
        builder.Services.AddHttpClient();

        // habilita logging no console e debug
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Logging.AddDebug();
        builder.Services.Configure<CompeticoesApiOptions>(
        builder.Configuration.GetSection("CompeticoesApi"));
        builder.Services.Configure<PixOptions>(
        builder.Configuration.GetSection("Pix"));
        var app = builder.Build();

        // Inicializa o banco com dados (SeedData)
        using (var scope = app.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<FutebolContext>();

            context.Database.Migrate();
            SeedData.Initialize(services);
            DbInitializer.Initialize(context);

            // Seed do admin inicial
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            if (!userManager.Users.Any())
            {
                var admin = new ApplicationUser
                {
                    UserName = "admin",
                    Email = "admin@comentarista.com",
                    Nome = "Administrador",
                    IsAdmin = true,
                    EmailConfirmed = true
                };

                // Senha inicial vem de configuração/ambiente (SeedAdmin:Password ou
                // SEEDADMIN__PASSWORD). Sem ela, gera uma senha forte aleatória e a
                // registra no log uma única vez — nunca usa default fixo no código.
                var logger = services.GetRequiredService<ILogger<Program>>();
                var seedPassword = app.Configuration["SeedAdmin:Password"];
                if (string.IsNullOrWhiteSpace(seedPassword))
                {
                    seedPassword = GerarSenhaForte();
                    logger.LogWarning(
                        "Usuário admin criado com senha gerada automaticamente: {SenhaTemporaria} — " +
                        "TROQUE imediatamente após o primeiro login.", seedPassword);
                }

                var resultadoAdmin = await userManager.CreateAsync(admin, seedPassword);
                if (!resultadoAdmin.Succeeded)
                    logger.LogError("Falha ao criar admin inicial: {Erros}",
                        string.Join("; ", resultadoAdmin.Errors.Select(e => e.Description)));
            }
        }

        // Respeita os headers X-Forwarded-* do nginx (proxy reverso) para que o
        // Kestrel saiba que o acesso externo é HTTPS e gere links/redirects corretos.
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        });

        // Tratamento de erros e HSTS. Em produção, não vaza stack trace ao usuário
        // e instrui o navegador a só acessar via HTTPS.
        if (app.Environment.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }
        else
        {
            app.UseExceptionHandler("/Home/Error");
            app.UseHsts(); // Strict-Transport-Security
        }

        // Headers de segurança aplicados a todas as respostas (inclui arquivos estáticos).
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;

            // Impede o navegador de "adivinhar" o content-type (mitiga MIME sniffing).
            headers["X-Content-Type-Options"] = "nosniff";
            // Bloqueia o site dentro de <iframe> (anti clickjacking) — legado.
            headers["X-Frame-Options"] = "DENY";
            // Limita o vazamento da URL de origem em requisições cross-site.
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            // Desliga APIs sensíveis do navegador que o app não usa.
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            // Não expõe a versão do framework.
            headers.Remove("X-Powered-By");

            // A marcação por vídeo (/MarcacaoVideo) é a única tela que embute um player
            // de terceiro: carrega o iframe_api do YouTube (script de fora), abre o
            // player num <iframe> e toca arquivo do disco por blob:. Sob a política
            // estrita as três coisas são bloqueadas SEM erro visível — a tela
            // simplesmente não reage ao "Carregar". O afrouxamento vale só para o path
            // dela; em qualquer outra página o site continua sem poder carregar script
            // nem frame de origem externa.
            var telaDeVideo = context.Request.Path.StartsWithSegments("/MarcacaoVideo");
            // O editor de lance (/EditorLance) também toca arquivo do disco, mas não usa
            // o YouTube: ganha só o blob: e continua sem script nem frame de fora.
            var tocaArquivoLocal = telaDeVideo || context.Request.Path.StartsWithSegments("/EditorLance");
            // O leitor de saves do FM27 roda Python em WebAssembly e carrega módulos por
            // blob:. O worker obedece à política do próprio arquivo, então só /fm27 (os
            // estáticos) ganha isso; a página /creators/fm27 segue com a estrita.
            var leitorDeSave = context.Request.Path.StartsWithSegments("/fm27");
            const string origensYoutube = "https://www.youtube.com https://www.youtube-nocookie.com";

            // Content-Security-Policy: trava origens de recursos. Mantém 'unsafe-inline'
            // porque o layout usa <script>/<style>/onclick inline; o ideal futuro é migrar
            // para nonces e remover o 'unsafe-inline' de script-src.
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                // Permite imagens externas via HTTPS (escudos/logos colados por URL) e data:.
                "img-src 'self' data: https:; " +
                "script-src 'self' 'unsafe-inline'" + (telaDeVideo ? " " + origensYoutube : "") +
                    (leitorDeSave ? " 'wasm-unsafe-eval' blob:" : "") + "; " +
                // 'unsafe-inline' + Google Fonts (usado via @import em algumas telas).
                "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
                "font-src 'self' data: https://fonts.gstatic.com; " +
                "connect-src 'self'; " +
                // Sem estas duas, o padrão cai em default-src 'self': o iframe do
                // YouTube e o <video src="blob:…"> do arquivo local não carregam.
                (telaDeVideo ? "frame-src 'self' " + origensYoutube + "; " : "") +
                (tocaArquivoLocal ? "media-src 'self' blob:; " : "") +
                "frame-ancestors 'none'; " +
                "base-uri 'self'; " +
                "form-action 'self'; " +
                "object-src 'none'";

            await next();
        });

        // Em produção, o nginx já força HTTPS e envia X-Forwarded-Proto: https, então
        // UseForwardedHeaders acima já faz Request.IsHttps=true e este redirect vira
        // no-op para tráfego legítimo. Em dev, pula: permite testar a API (app Android,
        // emulador) via HTTP puro sem lidar com o certificado autoassinado do Kestrel.
        if (!app.Environment.IsDevelopment())
        {
            app.UseHttpsRedirection();
        }
        // Cache-Control para estáticos: arquivos versionados via asp-append-version
        // (?v=hash — a URL muda quando o conteúdo muda) podem ser imutáveis por 1 ano;
        // os demais (libs, imagens de escudo) ganham 1 dia, pois a URL não muda se o
        // arquivo for substituído.
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                var cacheControl = ctx.Context.Request.Query.ContainsKey("v")
                    ? "public,max-age=31536000,immutable"
                    : "public,max-age=86400";
                ctx.Context.Response.Headers.CacheControl = cacheControl;
            }
        });
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}");

        // Endpoint anônimo por design: devolve só 200/503 sem dados sensíveis,
        // para que deploy e monitoramento consigam consultar sem autenticar.
        app.MapHealthChecks("/health");

        app.Run();
    }

    // Gera uma senha aleatória forte que satisfaz a política de senhas configurada.
    private static string GerarSenhaForte()
    {
        const string maiusculas = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string minusculas = "abcdefghijkmnopqrstuvwxyz";
        const string digitos = "23456789";
        const string especiais = "!@#$%*-_?";
        const string todos = maiusculas + minusculas + digitos + especiais;

        var chars = new List<char>
        {
            maiusculas[RandomNumberGenerator.GetInt32(maiusculas.Length)],
            minusculas[RandomNumberGenerator.GetInt32(minusculas.Length)],
            digitos[RandomNumberGenerator.GetInt32(digitos.Length)],
            especiais[RandomNumberGenerator.GetInt32(especiais.Length)],
        };

        while (chars.Count < 20)
            chars.Add(todos[RandomNumberGenerator.GetInt32(todos.Length)]);

        // Embaralha (Fisher–Yates) para não deixar os obrigatórios sempre no início.
        for (int i = chars.Count - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());
    }
}
