using System.Text;
using System.Text.Encodings.Web;
using ControleFutebolWeb.Filters;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.Campeonatos;
using ControleFutebolWeb.Models.ViewModels;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ControleFutebolWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<AccountController> _logger;
        private readonly PixOptions _pixOptions;
        private readonly IMemoryCache _cache;
        private readonly ControleFutebolWeb.Data.FutebolContext _context;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            IEmailSender emailSender,
            ILogger<AccountController> logger,
            Microsoft.Extensions.Options.IOptions<PixOptions> pixOptions,
            IMemoryCache cache,
            ControleFutebolWeb.Data.FutebolContext context)
        {
            _context = context;
            _userManager = userManager;
            _signInManager = signInManager;
            _emailSender = emailSender;
            _logger = logger;
            _pixOptions = pixOptions.Value;
            _cache = cache;
        }

        [AllowAnonymous]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewBag.ReturnUrl = returnUrl;
            ViewBag.Numeros = await NumerosDoAcervoAsync();
            return View();
        }

        // Números do painel esquerdo do login. Eram fixos no HTML ("+2.000",
        // "+84"...) e envelheciam; agora são as contagens reais, guardadas por
        // uma hora para a tela de login não bater no banco a cada visita.
        private async Task<(int Jogadores, int Competicoes, int Times, int Jogos)> NumerosDoAcervoAsync()
        {
            return await _cache.GetOrCreateAsync("login:numeros", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
                e.Size = 1; // o cache do app tem SizeLimit: toda entrada declara o tamanho
                return (await _context.Jogadores.CountAsync(),
                        await _context.Competicoes.CountAsync(),
                        await _context.Times.CountAsync(),
                        await _context.Jogos.CountAsync());
            });
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            ViewBag.Numeros = await NumerosDoAcervoAsync();
            if (!ModelState.IsValid) return View(model);

            // O campo aceita usuário ou e-mail (é o que o placeholder promete);
            // antes só o nome de usuário era procurado e quem digitava o e-mail
            // levava "senha inválida" sempre.
            var digitado = model.UserName.Trim();
            var usuario = await _userManager.FindByNameAsync(digitado);
            if (usuario == null && digitado.Contains('@'))
                usuario = await _userManager.FindByEmailAsync(digitado);
            if (usuario == null)
            {
                ModelState.AddModelError("", "Usuário ou senha inválidos.");
                return View(model);
            }

            var checagem = await _signInManager.CheckPasswordSignInAsync(usuario, model.Password, lockoutOnFailure: true);
            if (checagem.IsLockedOut)
            {
                // Depois de 5 erros a conta trava por 10 minutos (Program.cs). A
                // mensagem genérica fazia a pessoa achar que errava a senha e
                // continuar tentando.
                var fim = usuario.LockoutEnd?.UtcDateTime ?? DateTime.UtcNow;
                var minutos = Math.Max(1, (int)Math.Ceiling((fim - DateTime.UtcNow).TotalMinutes));
                ModelState.AddModelError("", $"Muitas tentativas com a senha errada. Por segurança, esta conta fica bloqueada por {(minutos == 1 ? "1 minuto" : $"{minutos} minutos")}. Se esqueceu a senha, use o link abaixo para criar outra.");
                return View(model);
            }
            if (!checagem.Succeeded)
            {
                ModelState.AddModelError("", "Usuário ou senha inválidos.");
                return View(model);
            }

            await _signInManager.SignInAsync(usuario, isPersistent: model.RememberMe);

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction("Index", "Home");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login");
        }

        // Destino do AssinaturaFilter para quem abriu uma tela de um módulo que o
        // plano não inclui. Quem tem o módulo (ou é admin) volta pra Home.
        [Authorize]
        public async Task<IActionResult> ModuloIndisponivel(ModuloSistema modulo)
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || usuario.IsAdmin || ModuloAcesso.Tem(usuario.Modulos, modulo))
                return RedirectToAction("Index", "Home");

            ViewBag.Modulo = modulo;
            ViewBag.Modulos = usuario.Modulos;
            return View();
        }

        // Destino do AssinaturaFilter para usuários com pagamento vencido.
        // Quem não está bloqueado (em dia, sem cobrança ou admin) volta pra Home.
        [Authorize]
        public async Task<IActionResult> Bloqueado()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || usuario.IsAdmin || !Filters.AssinaturaFilter.EstaInadimplente(usuario.AcessoPagoAte))
                return RedirectToAction("Index", "Home");

            ViewBag.VencidoEm = usuario.AcessoPagoAte!.Value;

            // QR de PIX estático para regularizar na hora, se a chave estiver
            // configurada (seção Pix do appsettings/env) e houver valor a cobrar.
            var valor = usuario.ValorMensalidade ?? _pixOptions.ValorPadrao;
            if (!string.IsNullOrWhiteSpace(_pixOptions.Chave) && valor > 0)
            {
                var payload = Helpers.PixHelper.GerarPayload(
                    _pixOptions.Chave, _pixOptions.NomeRecebedor, _pixOptions.Cidade, valor);

                ViewBag.PixPayload = payload;
                ViewBag.PixQrBase64 = Helpers.PixHelper.GerarQrPngBase64(payload);
                ViewBag.PixValor = valor;
            }

            return View();
        }

        // ── Assinatura e cadastro público ────────────────────────────────

        // Tela do botão "Assine": valor e o que a assinatura inclui.
        [AllowAnonymous]
        public IActionResult Assine()
        {
            ViewBag.Valor = _pixOptions.ValorAssinatura;
            return View();
        }

        [AllowAnonymous]
        public IActionResult Cadastro()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewBag.Valor = _pixOptions.ValorAssinatura;
            return View(new CadastroViewModel());
        }

        // Cria a conta "sob análise" (CadastroPendente), já entra com ela e manda
        // para a tela do PIX. O acesso só é liberado quando o admin confirma o
        // pagamento em /Account/Usuarios (AtivarCadastro).
        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cadastro(CadastroViewModel model)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewBag.Valor = _pixOptions.ValorAssinatura;

            // Robô que preencheu o campo escondido: finge que deu certo e não grava nada.
            if (!string.IsNullOrEmpty(model.Site))
                return RedirectToAction(nameof(Login));

            // Freio para cadastro em massa: até 5 tentativas por IP a cada hora.
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
            var chaveIp = $"cadastro:ip:{ip}";
            var tentativas = _cache.Get<int>(chaveIp);
            if (tentativas >= 5)
            {
                ModelState.AddModelError("", "Muitos cadastros feitos a partir desta conexão. Tente de novo daqui a uma hora.");
                return View(model);
            }

            var cpf = Helpers.DocumentoHelper.SoDigitos(model.Cpf);
            var cep = Helpers.DocumentoHelper.SoDigitos(model.Cep);
            var telefone = Helpers.DocumentoHelper.SoDigitos(model.Telefone);
            var uf = (model.Uf ?? "").Trim().ToUpperInvariant();
            var email = model.Email.Trim();
            var login = model.UserName.Trim();

            if (!string.IsNullOrEmpty(model.Cpf) && !Helpers.DocumentoHelper.CpfValido(cpf))
                ModelState.AddModelError(nameof(model.Cpf), "CPF inválido. Confira os números.");
            if (!string.IsNullOrEmpty(model.Cep) && cep.Length != 8)
                ModelState.AddModelError(nameof(model.Cep), "O CEP tem 8 números.");
            if (!string.IsNullOrEmpty(model.Telefone) && telefone.Length is not (10 or 11))
                ModelState.AddModelError(nameof(model.Telefone), "Informe o celular com DDD.");
            if (!string.IsNullOrEmpty(model.Uf) && !Helpers.DocumentoHelper.Ufs.Contains(uf))
                ModelState.AddModelError(nameof(model.Uf), "Escolha o estado.");
            if (model.DataNascimento is DateTime nasc)
            {
                var hoje = DateTime.UtcNow.AddHours(-3).Date;
                if (nasc.Date > hoje.AddYears(-12) || nasc.Date < hoje.AddYears(-110))
                    ModelState.AddModelError(nameof(model.DataNascimento), "Confira a data de nascimento.");
            }

            if (!ModelState.IsValid) return View(model);

            if (await _context.Users.AnyAsync(u => u.Cpf == cpf))
                ModelState.AddModelError(nameof(model.Cpf), "Já existe uma conta com este CPF. Se ela é sua, entre com o seu login ou use \"Esqueci minha senha\".");
            if (await _userManager.FindByNameAsync(login) != null)
                ModelState.AddModelError(nameof(model.UserName), "Este login já está em uso. Escolha outro.");
            if (await _userManager.FindByEmailAsync(email) != null)
                ModelState.AddModelError(nameof(model.Email), "Já existe uma conta com este e-mail.");

            if (!ModelState.IsValid) return View(model);

            _cache.Set(chaveIp, tentativas + 1, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
                Size = 1
            });

            string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

            var novo = new ApplicationUser
            {
                UserName = login,
                Email = email,
                Nome = model.Nome.Trim(),
                Cpf = cpf,
                DataNascimento = DateTime.SpecifyKind(model.DataNascimento!.Value.Date.AddHours(12), DateTimeKind.Utc),
                Telefone = telefone,
                PhoneNumber = telefone,
                Cep = cep,
                Logradouro = Limpo(model.Logradouro),
                NumeroEndereco = Limpo(model.NumeroEndereco),
                Complemento = Limpo(model.Complemento),
                Bairro = Limpo(model.Bairro),
                Cidade = Limpo(model.Cidade),
                Uf = uf,
                CadastroPendente = true,
                DataCadastro = DateTime.UtcNow,
                ValorMensalidade = _pixOptions.ValorAssinatura,
                Modulos = ModuloSistema.Analise,
                // Confirmado na ativação: até lá ninguém conferiu o e-mail.
                EmailConfirmed = false
            };

            IdentityResult resultado;
            try
            {
                resultado = await _userManager.CreateAsync(novo, model.Senha);
            }
            catch (DbUpdateException)
            {
                // Dois envios simultâneos com o mesmo CPF: o índice único barra o segundo.
                ModelState.AddModelError(nameof(model.Cpf), "Já existe uma conta com este CPF.");
                return View(model);
            }
            if (!resultado.Succeeded)
            {
                foreach (var erro in resultado.Errors)
                    ModelState.AddModelError(CampoDoErro(erro.Code), TraduzirErroIdentity(erro));
                return View(model);
            }

            _logger.LogInformation("[Cadastro] Nova conta {Login} ({Nome}) aguardando pagamento.", novo.UserName, novo.Nome);
            AvisarAdminsNovoCadastro(novo);

            await _signInManager.SignInAsync(novo, isPersistent: false);
            return RedirectToAction(nameof(AguardandoPagamento));
        }

        // Tela de "cadastro em análise" com o QR do PIX da assinatura. Destino do
        // AssinaturaFilter para toda conta com CadastroPendente.
        [Authorize]
        public async Task<IActionResult> AguardandoPagamento()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || !usuario.CadastroPendente)
                return RedirectToAction("Index", "Home");

            var valor = usuario.ValorMensalidade ?? _pixOptions.ValorAssinatura;
            ViewBag.Valor = valor;
            if (!string.IsNullOrWhiteSpace(_pixOptions.Chave) && valor > 0)
            {
                var payload = Helpers.PixHelper.GerarPayload(
                    _pixOptions.Chave, _pixOptions.NomeRecebedor, _pixOptions.Cidade, valor);
                ViewBag.PixPayload = payload;
                ViewBag.PixQrBase64 = Helpers.PixHelper.GerarQrPngBase64(payload);
            }

            return View(usuario);
        }

        // Preenche o endereço a partir do CEP (ViaCEP). Passa pelo servidor porque
        // a CSP do site só deixa o navegador falar com a própria origem.
        [AllowAnonymous, HttpGet]
        public async Task<IActionResult> BuscarCep(string cep, [FromServices] IHttpClientFactory httpFactory)
        {
            var digitos = Helpers.DocumentoHelper.SoDigitos(cep);
            if (digitos.Length != 8) return BadRequest();

            var chaveIp = $"cep:ip:{HttpContext.Connection.RemoteIpAddress}";
            var consultas = _cache.Get<int>(chaveIp);
            if (consultas >= 60) return StatusCode(StatusCodes.Status429TooManyRequests);
            _cache.Set(chaveIp, consultas + 1, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
                Size = 1
            });

            var endereco = await _cache.GetOrCreateAsync<CepEndereco?>($"cep:{digitos}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1);
                e.Size = 1;
                try
                {
                    var http = httpFactory.CreateClient();
                    http.Timeout = TimeSpan.FromSeconds(6);
                    using var doc = System.Text.Json.JsonDocument.Parse(
                        await http.GetStringAsync($"https://viacep.com.br/ws/{digitos}/json/"));
                    var r = doc.RootElement;
                    if (r.TryGetProperty("erro", out _)) return null;
                    string Ler(string p) => r.TryGetProperty(p, out var v) ? v.GetString() ?? "" : "";
                    return new CepEndereco(Ler("logradouro"), Ler("bairro"), Ler("localidade"), Ler("uf"));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Cadastro] Falha ao consultar o CEP {Cep} no ViaCEP.", digitos);
                    e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(1);
                    return null;
                }
            });

            return endereco == null ? NotFound()
                : Json(new { logradouro = endereco.Logradouro, bairro = endereco.Bairro, cidade = endereco.Cidade, uf = endereco.Uf });
        }

        private sealed record CepEndereco(string Logradouro, string Bairro, string Cidade, string Uf);

        // Admin confirmou o PIX: libera a conta e lança o pagamento, o que fixa o
        // vencimento (AcessoPagoAte) — a partir daí vale a cobrança mensal comum.
        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> AtivarCadastro(string id, DateTime? pagoAte)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();

            var usuario = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (usuario == null || !usuario.CadastroPendente)
            {
                TempData["Erro"] = "Cadastro não encontrado ou já ativado.";
                return RedirectToAction(nameof(Usuarios));
            }

            var hoje = DateTime.UtcNow.AddHours(-3).Date;
            var vencimento = (pagoAte ?? hoje.AddMonths(1)).Date;
            if (vencimento < hoje)
            {
                TempData["Erro"] = "O acesso pago até precisa ser hoje ou uma data futura.";
                return RedirectToAction(nameof(Usuarios));
            }

            var pagamento = new PagamentoUsuario
            {
                UsuarioId = usuario.Id,
                DataPagamento = DateTime.SpecifyKind(hoje.AddHours(12), DateTimeKind.Utc),
                PagoAte = DateTime.SpecifyKind(vencimento.AddHours(12), DateTimeKind.Utc),
                Valor = usuario.ValorMensalidade ?? _pixOptions.ValorAssinatura,
                Observacao = "Ativação do cadastro (PIX da assinatura)",
                DataRegistro = DateTime.UtcNow
            };
            _context.PagamentosUsuario.Add(pagamento);

            usuario.CadastroPendente = false;
            usuario.EmailConfirmed = true;
            usuario.AcessoPagoAte = pagamento.PagoAte;
            usuario.DataAtivacao = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            _cache.Remove($"layout-menu:{usuario.Id}");

            _logger.LogInformation("[Cadastro] {Login} ativado por {Admin}, pago até {PagoAte:yyyy-MM-dd}.",
                usuario.UserName, admin.UserName, pagamento.PagoAte);

            if (!string.IsNullOrWhiteSpace(usuario.Email))
            {
                var corpo = $"""
                    <p>Olá, {HtmlEncoder.Default.Encode(usuario.Nome)}.</p>
                    <p>Recebemos o seu pagamento e a sua conta no Análise de Craque está liberada até {pagamento.PagoAte:dd/MM/yyyy}.</p>
                    <p><a href="{Url.Action("Login", "Account", null, Request.Scheme)}">Entre com o seu login: {HtmlEncoder.Default.Encode(usuario.UserName ?? "")}</a></p>
                    <p>Garantia de {GarantiaAssinatura.Dias} dias: se não gostar, cancele até {GarantiaAssinatura.Brasilia(GarantiaAssinatura.PrazoAte(usuario)!.Value):dd/MM/yyyy 'às' HH:mm} em
                       <a href="{Url.Action("MinhaAssinatura", "Account", null, Request.Scheme)}">Minha assinatura</a> e devolvemos o valor pago.</p>
                    """;
                EnviarEmailEmSegundoPlano(usuario.Email, "Sua conta foi ativada — Análise de Craque", corpo);
            }

            TempData["Sucesso"] = $"Cadastro de {usuario.Nome} ativado — acesso liberado até {pagamento.PagoAte:dd/MM/yyyy}.";
            return RedirectToAction(nameof(Usuarios));
        }

        // ── Garantia de 7 dias ───────────────────────────────────────────

        // Situação da assinatura do cliente e, dentro dos 7 dias após a ativação,
        // o botão para cancelar e pedir o dinheiro de volta.
        [Authorize]
        public async Task<IActionResult> MinhaAssinatura()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null) return RedirectToAction(nameof(Login));
            if (usuario.CanceladoEm != null) return RedirectToAction(nameof(AssinaturaCancelada));
            if (usuario.CadastroPendente) return RedirectToAction(nameof(AguardandoPagamento));

            ViewBag.PodeCancelar = GarantiaAssinatura.PodeCancelar(usuario, DateTime.UtcNow);
            ViewBag.PrazoAte = GarantiaAssinatura.PrazoAte(usuario);
            ViewBag.ValorDevolucao = await ValorADevolverAsync(usuario);
            ViewBag.Valor = usuario.ValorMensalidade ?? _pixOptions.ValorAssinatura;
            return View(usuario);
        }

        // O cliente desiste dentro da garantia: o acesso acaba na hora, o pedido
        // fica registrado com o valor a devolver e os admins recebem o aviso para
        // devolver o PIX pelo banco.
        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarAssinatura(string? chavePix, string? motivo, bool confirmo)
        {
            var usuarioId = _userManager.GetUserId(User);
            var usuario = await _context.Users.FirstOrDefaultAsync(u => u.Id == usuarioId);
            if (usuario == null) return RedirectToAction(nameof(Login));
            if (usuario.CanceladoEm != null) return RedirectToAction(nameof(AssinaturaCancelada));

            if (!GarantiaAssinatura.PodeCancelar(usuario, DateTime.UtcNow))
            {
                TempData["Erro"] = $"O prazo de {GarantiaAssinatura.Dias} dias para cancelar com devolução já terminou.";
                return RedirectToAction(nameof(MinhaAssinatura));
            }
            if (!confirmo)
            {
                TempData["Erro"] = "Marque a caixa de confirmação para cancelar.";
                return RedirectToAction(nameof(MinhaAssinatura));
            }

            static string? Cortar(string? s, int max)
            {
                s = s?.Trim();
                return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
            }

            var pedido = new CancelamentoAssinatura
            {
                UsuarioId = usuario.Id,
                DataSolicitacao = DateTime.UtcNow,
                Valor = await ValorADevolverAsync(usuario),
                ChavePix = Cortar(chavePix, 140),
                Motivo = Cortar(motivo, 500)
            };
            _context.CancelamentosAssinatura.Add(pedido);
            usuario.CanceladoEm = pedido.DataSolicitacao;
            await _context.SaveChangesAsync();
            _cache.Remove($"layout-menu:{usuario.Id}");

            _logger.LogInformation("[Garantia] {Login} cancelou a assinatura; devolver R$ {Valor:N2}.", usuario.UserName, pedido.Valor);

            var h = HtmlEncoder.Default;
            var destino = pedido.ChavePix == null
                ? "para a conta de onde o pagamento saiu"
                : $"para a chave {h.Encode(pedido.ChavePix)}";
            if (!string.IsNullOrWhiteSpace(usuario.Email))
            {
                var corpo = $"""
                    <p>Olá, {h.Encode(usuario.Nome)}.</p>
                    <p>Recebemos o seu pedido de cancelamento da assinatura do Análise de Craque. O acesso foi encerrado e vamos devolver
                       <b>R$ {pedido.Valor:N2}</b> por PIX {destino}.</p>
                    <p>Você recebe outro e-mail assim que a devolução for feita.</p>
                    """;
                EnviarEmailEmSegundoPlano(usuario.Email, "Cancelamento recebido — Análise de Craque", corpo);
            }

            var paraAdmin = pedido.ChavePix == null
                ? "a conta de origem do PIX (opção \"devolver\" na transação recebida)"
                : $"chave PIX {h.Encode(pedido.ChavePix)}";
            var motivoAdmin = pedido.Motivo == null ? "" : $"<li>Motivo: {h.Encode(pedido.Motivo)}</li>";
            var corpoAdmin = $"""
                <p><b>{h.Encode(usuario.Nome)}</b> (login <code>{h.Encode(usuario.UserName ?? "")}</code>, CPF {Helpers.DocumentoHelper.FormatarCpf(usuario.Cpf)})
                   cancelou dentro da garantia de {GarantiaAssinatura.Dias} dias.</p>
                <ul>
                  <li>Devolver: <b>R$ {pedido.Valor:N2}</b></li>
                  <li>Para: {paraAdmin}</li>
                  {motivoAdmin}
                </ul>
                <p>Depois de devolver, confirme em <a href="{Url.Action("Usuarios", "Account", null, Request.Scheme)}">Usuários</a>: o cliente é avisado por e-mail.</p>
                """;
            foreach (var email in EmailsDosAdmins())
                EnviarEmailEmSegundoPlano(email, $"Cancelamento com devolução: {usuario.Nome}", corpoAdmin);

            return RedirectToAction(nameof(AssinaturaCancelada));
        }

        // Destino do AssinaturaFilter para quem cancelou: mostra se a devolução
        // ainda está pendente ou já foi feita.
        [Authorize]
        public async Task<IActionResult> AssinaturaCancelada()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || usuario.CanceladoEm == null) return RedirectToAction("Index", "Home");

            ViewBag.Pedido = await _context.CancelamentosAssinatura.AsNoTracking()
                .Where(c => c.UsuarioId == usuario.Id)
                .OrderByDescending(c => c.DataSolicitacao)
                .FirstOrDefaultAsync();
            return View(usuario);
        }

        // Admin devolveu o PIX no banco: fecha o pedido, anota nos lançamentos
        // de /Pagamentos e avisa o cliente.
        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmarDevolucao(int id)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();

            var pedido = await _context.CancelamentosAssinatura.Include(c => c.Usuario).FirstOrDefaultAsync(c => c.Id == id);
            if (pedido == null || pedido.DevolvidoEm != null)
            {
                TempData["Erro"] = "Pedido não encontrado ou devolução já confirmada.";
                return RedirectToAction(nameof(Usuarios));
            }

            pedido.DevolvidoEm = DateTime.UtcNow;
            pedido.DevolvidoPor = admin.UserName;

            var desde = pedido.Usuario.DataAtivacao?.AddMinutes(-1) ?? DateTime.MinValue;
            var nota = $"Devolvido em {GarantiaAssinatura.Brasilia(DateTime.UtcNow):dd/MM/yyyy} (garantia de {GarantiaAssinatura.Dias} dias)";
            foreach (var p in await _context.PagamentosUsuario
                         .Where(p => p.UsuarioId == pedido.UsuarioId && p.DataRegistro >= desde).ToListAsync())
                p.Observacao = string.IsNullOrWhiteSpace(p.Observacao) ? nota : $"{p.Observacao} · {nota}";
            await _context.SaveChangesAsync();

            _logger.LogInformation("[Garantia] Devolução de R$ {Valor:N2} para {Login} confirmada por {Admin}.",
                pedido.Valor, pedido.Usuario.UserName, admin.UserName);

            if (!string.IsNullOrWhiteSpace(pedido.Usuario.Email))
            {
                var corpo = $"""
                    <p>Olá, {HtmlEncoder.Default.Encode(pedido.Usuario.Nome)}.</p>
                    <p>Devolvemos <b>R$ {pedido.Valor:N2}</b> por PIX, referente ao cancelamento da sua assinatura do Análise de Craque.
                       Confira no extrato do seu banco.</p>
                    """;
                EnviarEmailEmSegundoPlano(pedido.Usuario.Email, "Devolução feita — Análise de Craque", corpo);
            }

            TempData["Sucesso"] = $"Devolução de R$ {pedido.Valor:N2} para {pedido.Usuario.Nome} confirmada; o cliente foi avisado por e-mail.";
            return RedirectToAction(nameof(Usuarios));
        }

        // Tudo o que foi pago desde a ativação (normalmente só o PIX dela).
        private async Task<decimal> ValorADevolverAsync(ApplicationUser usuario)
        {
            if (usuario.DataAtivacao == null) return 0m;
            var desde = usuario.DataAtivacao.Value.AddMinutes(-1);
            var valores = await _context.PagamentosUsuario
                .Where(p => p.UsuarioId == usuario.Id && p.DataRegistro >= desde)
                .Select(p => p.Valor)
                .ToListAsync();
            var pago = valores.Sum();
            return pago > 0 ? pago : usuario.ValorMensalidade ?? _pixOptions.ValorAssinatura;
        }

        private List<string> EmailsDosAdmins() => _userManager.Users
            .Where(u => u.IsAdmin && u.Email != null && u.Email != "")
            .Select(u => u.Email!)
            .ToList();

        // Avisa por e-mail os admins que têm e-mail: o cadastro só anda quando
        // alguém confere o PIX e ativa a conta.
        private void AvisarAdminsNovoCadastro(ApplicationUser novo)
        {
            var emails = EmailsDosAdmins();
            if (emails.Count == 0) return;

            var h = HtmlEncoder.Default;
            var corpo = $"""
                <p>Novo cadastro aguardando o PIX de R$ {(novo.ValorMensalidade ?? 0):N2}:</p>
                <ul>
                  <li><b>{h.Encode(novo.Nome)}</b> — login <code>{h.Encode(novo.UserName ?? "")}</code></li>
                  <li>CPF {Helpers.DocumentoHelper.FormatarCpf(novo.Cpf)} · {h.Encode(novo.Email ?? "")} · {Helpers.DocumentoHelper.FormatarTelefone(novo.Telefone)}</li>
                  <li>{h.Encode(novo.Cidade ?? "")}/{h.Encode(novo.Uf ?? "")}</li>
                </ul>
                <p>Quando o pagamento cair, ative em <a href="{Url.Action("Usuarios", "Account", null, Request.Scheme)}">Usuários</a>.</p>
                """;
            foreach (var email in emails)
                EnviarEmailEmSegundoPlano(email, $"Novo cadastro: {novo.Nome}", corpo);
        }

        // SMTP pode levar segundos (ou estourar o timeout): não segura a resposta
        // do cadastro/ativação por causa do e-mail. O SmtpEmailSender só depende
        // de configuração e logger, então sobrevive ao fim da requisição.
        private void EnviarEmailEmSegundoPlano(string para, string assunto, string corpo)
        {
            var sender = _emailSender;
            var logger = _logger;
            _ = Task.Run(async () =>
            {
                try { await sender.EnviarAsync(para, assunto, corpo); }
                catch (Exception ex) { logger.LogError(ex, "[Cadastro] Falha ao enviar e-mail \"{Assunto}\" para {Para}.", assunto, para); }
            });
        }

        private static string CampoDoErro(string codigo) => codigo switch
        {
            var c when c.StartsWith("Password") => nameof(CadastroViewModel.Senha),
            "DuplicateUserName" or "InvalidUserName" => nameof(CadastroViewModel.UserName),
            "DuplicateEmail" or "InvalidEmail" => nameof(CadastroViewModel.Email),
            _ => ""
        };

        private static string TraduzirErroIdentity(IdentityError erro) => erro.Code switch
        {
            "PasswordTooShort" => "A senha precisa ter pelo menos 8 caracteres.",
            "PasswordRequiresDigit" => "A senha precisa ter pelo menos um número.",
            "PasswordRequiresLower" => "A senha precisa ter pelo menos uma letra minúscula.",
            "PasswordRequiresUpper" => "A senha precisa ter pelo menos uma letra maiúscula.",
            "PasswordRequiresNonAlphanumeric" => "A senha precisa ter pelo menos um símbolo (ex.: ! @ # $).",
            "PasswordRequiresUniqueChars" => "A senha precisa ter pelo menos 4 caracteres diferentes.",
            "DuplicateUserName" => "Este login já está em uso. Escolha outro.",
            "InvalidUserName" => "Login inválido: use letras sem acento, números, ponto, hífen ou sublinhado.",
            "DuplicateEmail" => "Já existe uma conta com este e-mail.",
            "InvalidEmail" => "E-mail inválido.",
            _ => erro.Description
        };

        // ── Recuperação de senha ─────────────────────────────────────────

        [AllowAnonymous]
        public IActionResult ForgotPassword() => View();

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var usuario = await _userManager.FindByEmailAsync(model.Email);
            if (usuario != null && await _userManager.IsEmailConfirmedAsync(usuario))
            {
                try
                {
                    var token = await _userManager.GeneratePasswordResetTokenAsync(usuario);
                    var tokenCodificado = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

                    var link = Url.Action("ResetPassword", "Account",
                        new { userId = usuario.Id, code = tokenCodificado },
                        protocol: Request.Scheme);

                    var corpo = $"""
                        <p>Olá, {HtmlEncoder.Default.Encode(usuario.Nome)}.</p>
                        <p>Recebemos um pedido para redefinir a senha da sua conta no Comentarista.</p>
                        <p><a href="{link}">Clique aqui para criar uma nova senha</a></p>
                        <p>Se você não pediu essa redefinição, ignore este e-mail.</p>
                        """;

                    await _emailSender.EnviarAsync(usuario.Email!, "Redefinição de senha — Comentarista", corpo);
                }
                catch (Exception ex)
                {
                    // Nunca deixa falha de SMTP virar erro 500 pro usuário nem vazar
                    // se o e-mail existe na base — só registra e segue pra confirmação genérica.
                    _logger.LogError(ex, "Falha ao enviar e-mail de redefinição de senha para {Email}", model.Email);
                }
            }

            // Não revela se o e-mail existe ou não na base (evita enumeração de usuários).
            return View("ForgotPasswordConfirmation");
        }

        [AllowAnonymous]
        public IActionResult ResetPassword(string? userId, string? code)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
                return RedirectToAction("Login");

            string token;
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return RedirectToAction("Login");
            }

            var model = new ResetPasswordViewModel { UserId = userId, Token = token };
            return View(model);
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var usuario = await _userManager.FindByIdAsync(model.UserId);
            if (usuario == null)
                return View("ResetPasswordConfirmation");

            var result = await _userManager.ResetPasswordAsync(usuario, model.Token, model.NovaSenha);
            if (result.Succeeded)
                return View("ResetPasswordConfirmation");

            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Description);

            return View(model);
        }

        // ── Gerenciamento de usuários (admin only) ──────────────────────

        [Authorize]
        public async Task<IActionResult> Usuarios()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || !usuario.IsAdmin)
                return Forbid();

            var usuarios = _userManager.Users
                .OrderByDescending(u => u.UltimoAcesso)
                .ThenBy(u => u.Nome)
                .ToList();

            // Garantia de 7 dias: pedidos com o PIX ainda por devolver.
            ViewBag.Devolucoes = await _context.CancelamentosAssinatura.AsNoTracking()
                .Include(c => c.Usuario)
                .Where(c => c.DevolvidoEm == null)
                .OrderBy(c => c.DataSolicitacao)
                .ToListAsync();
            return View(usuarios);
        }

        [Authorize]
        public async Task<IActionResult> CriarUsuario()
        {
            var usuario = await _userManager.GetUserAsync(User);
            if (usuario == null || !usuario.IsAdmin) return Forbid();
            return View();
        }

        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> CriarUsuario(CriarUsuarioViewModel model)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();

            if (!ModelState.IsValid) return View(model);

            var novoUsuario = new ApplicationUser
            {
                UserName = model.UserName,
                // Campo vazio vira null (não string vazia) — e-mail é opcional aqui.
                Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email,
                Nome = model.Nome,
                IsAdmin = model.IsAdmin,
                EhAutorBlog = model.EhAutorBlog,
                Modulos = (model.ModuloAnalise ? ModuloSistema.Analise : ModuloSistema.Nenhum)
                        | (model.ModuloCampeonatos ? ModuloSistema.Campeonatos : ModuloSistema.Nenhum),
                EmailConfirmed = true
            };

            var result = await _userManager.CreateAsync(novoUsuario, model.Password);
            if (result.Succeeded)
            {
                TempData["Sucesso"] = $"Usuário {model.Nome} criado com sucesso.";
                return RedirectToAction("Usuarios");
            }

            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Description);

            return View(model);
        }

        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirUsuario(string id)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();
            if (id == admin.Id)
            {
                TempData["Erro"] = "Você não pode excluir sua própria conta.";
                return RedirectToAction("Usuarios");
            }

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario != null)
            {
                // Posts públicos não podem sumir junto com o usuário (FK Restrict em
                // blogposts.autorid). Exclua/reatribua os posts antes.
                if (await _context.BlogPosts.AnyAsync(p => p.AutorId == id))
                {
                    TempData["Erro"] = $"{usuario.Nome} tem posts no blog e não pode ser excluído. " +
                        "Exclua os posts dele em /blog/admin antes.";
                    return RedirectToAction("Usuarios");
                }

                // Tudo ou nada: se a conta não sair, os dados dela voltam. O UserManager
                // usa este mesmo contexto, então entra na transação.
                await using var transacao = await _context.Database.BeginTransactionAsync();
                try
                {
                    await ExclusaoUsuarioHelper.ApagarDadosPessoaisAsync(_context, id);
                    var resultado = await _userManager.DeleteAsync(usuario);
                    if (!resultado.Succeeded)
                        throw new DbUpdateException(string.Join(" ", resultado.Errors.Select(e => e.Description)));
                    await transacao.CommitAsync();
                }
                catch (DbUpdateException ex)
                {
                    await transacao.RollbackAsync();
                    _logger.LogError(ex, "[ExcluirUsuario] Falha ao excluir o usuário {Id}.", id);
                    TempData["Erro"] = $"Não foi possível excluir {usuario.Nome}. Nada foi apagado.";
                    return RedirectToAction("Usuarios");
                }
            }

            TempData["Sucesso"] = "Usuário excluído.";
            return RedirectToAction("Usuarios");
        }

        // POST: alterna a flag "Autor do blog" de um usuário (admin only).
        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarAutorBlog(string id)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null)
            {
                TempData["Erro"] = "Usuário não encontrado.";
                return RedirectToAction("Usuarios");
            }

            usuario.EhAutorBlog = !usuario.EhAutorBlog;
            await _userManager.UpdateAsync(usuario);

            TempData["Sucesso"] = usuario.EhAutorBlog
                ? $"{usuario.Nome} agora é autor do blog."
                : $"{usuario.Nome} não é mais autor do blog.";
            return RedirectToAction("Usuarios");
        }

        // POST: liga/desliga um módulo do plano de um usuário (admin only). Vale na
        // próxima requisição dele: o AssinaturaFilter lê Modulos do banco a cada uma.
        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarModulo(string id, ModuloSistema modulo)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();
            if (modulo is not (ModuloSistema.Analise or ModuloSistema.Campeonatos)) return BadRequest();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null)
            {
                TempData["Erro"] = "Usuário não encontrado.";
                return RedirectToAction("Usuarios");
            }

            usuario.Modulos ^= modulo;
            await _userManager.UpdateAsync(usuario);
            // O menu do layout fica em cache por 60s; sem isto ele mostraria o plano antigo.
            _cache.Remove($"layout-menu:{usuario.Id}");

            var ligado = ModuloAcesso.Tem(usuario.Modulos, modulo);
            TempData["Sucesso"] = $"{ModuloAcesso.Nome(modulo)}: {(ligado ? "liberado para" : "removido de")} {usuario.Nome}.";
            return RedirectToAction("Usuarios");
        }

        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> RedefinirSenha(string id, string novaSenha)
        {
            var admin = await _userManager.GetUserAsync(User);
            if (admin == null || !admin.IsAdmin) return Forbid();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null)
            {
                TempData["Erro"] = "Usuário não encontrado.";
                return RedirectToAction("Usuarios");
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(usuario);
            var result = await _userManager.ResetPasswordAsync(usuario, token, novaSenha);

            TempData[result.Succeeded ? "Sucesso" : "Erro"] = result.Succeeded
                ? $"Senha de {usuario.Nome} redefinida."
                : string.Join(", ", result.Errors.Select(e => e.Description));

            return RedirectToAction("Usuarios");
        }
    }
}
