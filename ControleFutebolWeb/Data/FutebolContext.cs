using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.Campeonatos;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ControleFutebolWeb.Data
{
    public class FutebolContext : IdentityDbContext<ApplicationUser>
    {
        public FutebolContext(DbContextOptions<FutebolContext> options) : base(options) { }

        public DbSet<Time> Times { get; set; }
        public DbSet<Jogador> Jogadores { get; set; }
        public DbSet<Jogo> Jogos { get; set; }
        public DbSet<Nota> Notas { get; set; }
        public DbSet<Nacionalidade> Nacionalidades { get; set; }
        public DbSet<Formacao> Formacoes { get; set; }
        public DbSet<PosicaoFormacao> PosicoesFormacao { get; set; }
        public DbSet<Escalacao> Escalacoes { get; set; }
        public DbSet<EscalacaoSeta> SetasEscalacao { get; set; }
        public DbSet<Gol> Gols { get; set; }
        public DbSet<Cartao> Cartoes { get; set; }
        public DbSet<CartaoOficialTime> CartoesOficiaisTimes { get; set; }
        public DbSet<Competicao> Competicoes { get; set; }
        public DbSet<TimeEscalacaoPadrao> TimeEscalacaoPadrao { get; set; }
        public DbSet<Notadetalhe> NotaDetalhes { get; set; }
        public DbSet<CraqueDaPartida> CraquesDaPartida { get; set; }
        public DbSet<Treinador> Treinadores { get; set; }
        public DbSet<TreinadorHistorico> TreinadoresHistorico { get; set; }
        public DbSet<Assistencia> Assistencias { get; set; }
        public DbSet<TransfermarktSincronizacaoLog> TransfermarktSincronizacaoLogs { get; set; }
        public DbSet<Substituicao> Substituicoes { get; set; }
        public DbSet<PenaltiPerdido> PenaltisPerdidos { get; set; }
        public DbSet<PenaltiDisputa> PenaltisDisputa { get; set; }
        public DbSet<EstatisticaJogador> EstatisticasJogador { get; set; }
        public DbSet<CriterioNota> CriteriosNota { get; set; }
        public DbSet<AnotacaoTime> AnotacoesTime { get; set; }
        public DbSet<AnotacaoTimeMencao> AnotacoesTimeMencoes { get; set; }
        public DbSet<AnotacaoJogador> AnotacoesJogador { get; set; }
        public DbSet<AnotacaoTreinador> AnotacoesTreinador { get; set; }
        public DbSet<AnotacaoCompeticao> AnotacoesCompeticao { get; set; }
        public DbSet<JogoAnalisadoUsuario> JogosAnalisadosUsuario { get; set; }
        public DbSet<ObservacaoJogoUsuario> ObservacoesJogoUsuario { get; set; }
        public DbSet<ObservacaoJogoTag> ObservacoesJogoTag { get; set; }
        public DbSet<ObservacaoJogoTagMencao> ObservacoesJogoTagMencoes { get; set; }
        public DbSet<CuriosidadeRegistrada> CuriosidadesRegistradas { get; set; }
        public DbSet<CompeticaoTopTierUsuario> CompeticoesTopTierUsuario { get; set; }
        public DbSet<TimeFavoritoUsuario> TimesFavoritosUsuario { get; set; }
        public DbSet<JogadorObservado> JogadoresObservados { get; set; }
        public DbSet<CompeticaoHomeUsuario> CompeticoesHomeUsuario { get; set; }
        public DbSet<CompeticaoHeroUsuario> CompeticoesHeroUsuario { get; set; }
        public DbSet<SimulacaoJogoUsuario> SimulacoesJogoUsuario { get; set; }
        public DbSet<Jogada> Jogadas { get; set; }
        public DbSet<CronometroPartida> CronometrosPartida { get; set; }
        public DbSet<FaseTatica> FasesTaticas { get; set; }
        public DbSet<CuriosidadeTime> CuriosidadesTime { get; set; }
        public DbSet<SelecaoCopaUsuario> SelecoesCopaUsuario { get; set; }
        public DbSet<Transferencia> Transferencias { get; set; }
        public DbSet<JogadorTransferencias> JogadoresTransferencias { get; set; }
        public DbSet<CompeticaoFase> CompeticaoFases { get; set; }
        public DbSet<PagamentoUsuario> PagamentosUsuario { get; set; }
        public DbSet<CancelamentoAssinatura> CancelamentosAssinatura { get; set; }
        public DbSet<AnaliseCompartilhada> AnalisesCompartilhadas { get; set; }
        public DbSet<BlogPost> BlogPosts { get; set; }
        public DbSet<BlogCategoria> BlogCategorias { get; set; }
        public DbSet<BlogTag> BlogTags { get; set; }
        public DbSet<BlogPostTag> BlogPostTags { get; set; }
        public DbSet<AcessoPublico> AcessosPublicos { get; set; }
        public DbSet<JogoIndisponivel> JogosIndisponiveis { get; set; }
        public DbSet<MarcacaoVideo> MarcacoesVideo { get; set; }

        // 🔹 Módulo de campeonatos próprios (ver CampeonatosModelConfig)
        public DbSet<TimeProprio> TimesProprios { get; set; }
        public DbSet<JogadorProprio> JogadoresProprios { get; set; }
        public DbSet<ElencoItem> ItensElenco { get; set; }
        public DbSet<Campeonato> Campeonatos { get; set; }
        public DbSet<CampeonatoFase> CampeonatoFases { get; set; }
        public DbSet<CampeonatoParticipante> CampeonatoParticipantes { get; set; }
        public DbSet<PartidaCampeonato> PartidasCampeonato { get; set; }
        public DbSet<EventoPartidaCampeonato> EventosPartidaCampeonato { get; set; }

        public override int SaveChanges()
        {
            AjustarDatasParaUtc();
            return base.SaveChanges();
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            AjustarDatasParaUtc();
            return await base.SaveChangesAsync(cancellationToken);
        }

        private void AjustarDatasParaUtc()
        {
            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State != EntityState.Added && entry.State != EntityState.Modified) continue;

                foreach (var property in entry.Properties)
                {
                    var columnType = property.Metadata.GetColumnType();
                    bool isWithTz = columnType != null &&
                        columnType.Contains("with time zone", StringComparison.OrdinalIgnoreCase);

                    if (!isWithTz) continue; // pula timestamp without time zone

                    if (property.Metadata.ClrType == typeof(DateTime))
                    {
                        var valor = (DateTime)property.CurrentValue!;
                        if (valor.Kind != DateTimeKind.Utc)
                            property.CurrentValue = valor.ToUniversalTime();
                    }
                    else if (property.Metadata.ClrType == typeof(DateTime?))
                    {
                        var valor = (DateTime?)property.CurrentValue;
                        if (valor.HasValue && valor.Value.Kind != DateTimeKind.Utc)
                            property.CurrentValue = valor.Value.ToUniversalTime();
                    }
                }
            }
        }


        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.UseSerialColumns();

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    // Só aplica converter UTC em colunas "timestamp with time zone"
                    var columnType = property.GetColumnType();
                    bool isTimestampWithTz = columnType != null &&
                        columnType.Contains("with time zone", StringComparison.OrdinalIgnoreCase);

                    if (property.ClrType == typeof(DateTime) && isTimestampWithTz)
                    {
                        property.SetValueConverter(new ValueConverter<DateTime, DateTime>(
                            v => DateTime.SpecifyKind(v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(), DateTimeKind.Utc),
                            v => DateTime.SpecifyKind(v, DateTimeKind.Utc)
                        ));
                    }
                    else if (property.ClrType == typeof(DateTime?) && isTimestampWithTz)
                    {
                        property.SetValueConverter(new ValueConverter<DateTime?, DateTime?>(
                            v => v.HasValue ? DateTime.SpecifyKind(v.Value.Kind == DateTimeKind.Utc ? v.Value : v.Value.ToUniversalTime(), DateTimeKind.Utc) : v,
                            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v
                        ));
                    }
                }
            }

            // Gols
            modelBuilder.Entity<Gol>(entity =>
            {
                entity.ToTable("gols");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.JogoId).HasColumnName("jogoid");
                entity.Property(e => e.JogadorId).HasColumnName("jogadorid");
                entity.Property(e => e.Minuto).HasColumnName("minuto");
                entity.Property(e => e.Contra).HasColumnName("contra");

                entity.HasOne(e => e.Jogo)
                    .WithMany()
                    .HasForeignKey(e => e.JogoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Jogador)
                    .WithMany()
                    .HasForeignKey(e => e.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Assistencias
            modelBuilder.Entity<Assistencia>(entity =>
            {
                entity.ToTable("assistencias");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.JogoId).HasColumnName("jogoid");
                entity.Property(e => e.JogadorId).HasColumnName("jogadorid");
                entity.Property(e => e.Minuto).HasColumnName("minuto");

                entity.HasOne(e => e.Jogo)
                    .WithMany()
                    .HasForeignKey(e => e.JogoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Jogador)
                    .WithMany()
                    .HasForeignKey(e => e.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Cartoes
            modelBuilder.Entity<Cartao>(entity =>
            {
                entity.ToTable("cartoes");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.JogoId).HasColumnName("jogoid");
                entity.Property(e => e.JogadorId).HasColumnName("jogadorid");
                entity.Property(e => e.Minuto).HasColumnName("minuto");
                entity.Property(e => e.Tipo).HasColumnName("tipo");

                entity.HasOne(e => e.Jogo)
                    .WithMany()
                    .HasForeignKey(e => e.JogoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Jogador)
                    .WithMany()
                    .HasForeignKey(e => e.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
            });



            // Substituicoes
            modelBuilder.Entity<Substituicao>(entity =>
            {
                entity.ToTable("substituicoes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.JogoId).HasColumnName("jogoid");
                entity.Property(e => e.JogadorEntrouId).HasColumnName("jogadorentroud");
                entity.Property(e => e.JogadorSaiuId).HasColumnName("jogadorsaiuid");
                entity.Property(e => e.Minuto).HasColumnName("minuto");
                entity.Property(e => e.IsTimeCasa).HasColumnName("istimecasa");

                entity.HasOne(e => e.Jogo)
                    .WithMany()
                    .HasForeignKey(e => e.JogoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.JogadorEntrou)
                    .WithMany()
                    .HasForeignKey(e => e.JogadorEntrouId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.JogadorSaiu)
                    .WithMany()
                    .HasForeignKey(e => e.JogadorSaiuId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // 🔹 Exemplo específico para Jogo.Data
            modelBuilder.Entity<Jogo>()
                .Property(j => j.Data)
                .HasColumnType("timestamp with time zone")
                .HasConversion(
                    v => v.HasValue ? DateTime.SpecifyKind(v.Value.ToUniversalTime(), DateTimeKind.Utc) : (DateTime?)null,
                    v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : (DateTime?)null
                );

            // 🔹 Exemplo específico para TransfermarktSincronizacaoLog.Data
            modelBuilder.Entity<TransfermarktSincronizacaoLog>()
                .Property(l => l.Data)
                .HasColumnType("timestamp with time zone")
                .HasConversion(
                    v => DateTime.SpecifyKind(v.ToUniversalTime(), DateTimeKind.Utc),
                    v => DateTime.SpecifyKind(v, DateTimeKind.Utc)
                );

            // 🔹 Tipos de coluna específicos
            modelBuilder.Entity<Jogador>()
                .Property(j => j.DataNascimento)
                .HasColumnType("timestamp without time zone")
                .IsRequired(false);

            modelBuilder.Entity<Jogador>()
                .HasOne(j => j.Selecao)
                .WithMany()
                .HasForeignKey(j => j.SelecaoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Treinador>()
                .Property(t => t.DataNascimento)
                .HasConversion(
                    v => v.HasValue ? DateTime.SpecifyKind(v.Value.ToUniversalTime(), DateTimeKind.Utc) : (DateTime?)null,
                    v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : (DateTime?)null
                )
                .IsRequired(false);

            modelBuilder.Entity<Nota>()
                .HasOne(n => n.Usuario)
                .WithMany()
                .HasForeignKey(n => n.UsuarioId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            // 🔹 Índices para acelerar filtros/joins frequentes em relatórios e listagens.
            // (As FKs JogoId/JogadorId/CompeticaoId já são indexadas automaticamente pelo EF.)
            // CPF do cadastro público: um por conta (contas antigas não têm, daí o filtro).
            modelBuilder.Entity<ApplicationUser>().HasIndex(u => u.Cpf).IsUnique().HasFilter("cpf IS NOT NULL");
            // Garantia de 7 dias: o pedido some junto se a conta for excluída.
            modelBuilder.Entity<CancelamentoAssinatura>(e =>
            {
                e.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
                e.Property(c => c.ChavePix).HasMaxLength(140);
                e.Property(c => c.Motivo).HasMaxLength(500);
                e.HasIndex(c => c.DevolvidoEm);
            });
            modelBuilder.Entity<Jogo>().HasIndex(j => j.Temporada);
            // Data é filtrada por intervalo em "Jogos de Hoje" e usada em ORDER BY
            // em várias listagens — sem índice vira seq scan com a tabela grande.
            modelBuilder.Entity<Jogo>().HasIndex(j => j.Data);
            // LinkDetalhes guarda o fixture da api-football ("apifoot:1387859"), que
            // identifica a partida sozinho. O índice é ÚNICO porque o anti-duplicata da
            // sincronização (ApiFootballService.IncluirOuAtualizarJogo) consulta o banco:
            // duas sincronizações rodando ao mesmo tempo não enxergam a linha uma da outra
            // e gravavam o mesmo jogo duas vezes — foi assim que a Ligue 1 2025/26 ficou
            // com 32 partidas repetidas, o PSG com 40 jogos na tabela e o título sumiu.
            modelBuilder.Entity<Jogo>().HasIndex(j => j.LinkDetalhes).IsUnique();
            modelBuilder.Entity<Jogador>().HasIndex(j => j.Posicao);
            // Mesma história do LinkDetalhes acima, agora com o jogador: ResolverJogador
            // procura o IdApi no banco antes de criar, mas duas importações simultâneas
            // não enxergam a linha uma da outra e gravam o mesmo atleta duas vezes — foi
            // assim que o Basaksehir ficou com Ozan Tufan, Umut Nayir, Melih Kabasakal e
            // Rene Mitongo em dobro. O filtro deixa de fora quem ainda nao tem id da API
            // (estreante entra com IdApi nulo ate a API atribuir o dele).
            modelBuilder.Entity<Jogador>()
                .HasIndex(j => j.IdApi)
                .IsUnique()
                .HasFilter("idapi IS NOT NULL");
            modelBuilder.Entity<Nota>().HasIndex(n => new { n.UsuarioId, n.JogoId, n.JogadorId });
            modelBuilder.Entity<Escalacao>().HasIndex(e => new { e.JogoId, e.UsuarioId });
            modelBuilder.Entity<ObservacaoJogoTag>().HasIndex(o => new { o.JogadorId, o.UsuarioId });
            // Um favorito por time e usuário: dois cliques rápidos na estrela não duplicam.
            modelBuilder.Entity<TimeFavoritoUsuario>().HasIndex(f => new { f.UsuarioId, f.TimeId }).IsUnique();
            // Idem na lista de observação do diretor esportivo.
            modelBuilder.Entity<JogadorObservado>(entity =>
            {
                entity.HasIndex(o => new { o.UsuarioId, o.JogadorId }).IsUnique();
                entity.Property(o => o.Comentario).HasMaxLength(JogadorObservado.MaximoComentario);
            });
            // Contador de acessos da área pública: uma linha por (ferramenta, dia).
            // ÚNICO porque o incremento é um upsert — duas requisições simultâneas do
            // mesmo dia não podem criar duas linhas para a mesma ferramenta.
            modelBuilder.Entity<AcessoPublico>()
                .HasIndex(a => new { a.Ferramenta, a.Dia })
                .IsUnique();

            // Menções a jogadores dentro do texto de uma observação (via "@Nome"):
            // apagar a observação apaga suas menções junto.
            modelBuilder.Entity<ObservacaoJogoTagMencao>(entity =>
            {
                entity.HasOne(m => m.ObservacaoJogoTag).WithMany()
                    .HasForeignKey(m => m.ObservacaoJogoTagId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(m => m.Jogador).WithMany()
                    .HasForeignKey(m => m.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(m => m.JogadorId);
                entity.HasIndex(m => m.ObservacaoJogoTagId);
            });

            // Menções a jogadores dentro do texto de uma anotação de time (via "@Nome"):
            // apagar a anotação (ou o jogador) apaga as menções junto.
            modelBuilder.Entity<AnotacaoTimeMencao>(entity =>
            {
                entity.HasOne(m => m.AnotacaoTime).WithMany()
                    .HasForeignKey(m => m.AnotacaoTimeId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(m => m.Jogador).WithMany()
                    .HasForeignKey(m => m.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(m => m.JogadorId);
                entity.HasIndex(m => m.AnotacaoTimeId);
            });

            // Anotações do jogador: apagar o jogador leva as anotações dele junto.
            modelBuilder.Entity<AnotacaoJogador>(entity =>
            {
                entity.HasOne(a => a.Jogador).WithMany()
                    .HasForeignKey(a => a.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(a => new { a.JogadorId, a.UsuarioId });
            });

            modelBuilder.Entity<AnotacaoTreinador>(entity =>
            {
                entity.HasOne(a => a.Treinador).WithMany()
                    .HasForeignKey(a => a.TreinadorId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(a => new { a.TreinadorId, a.UsuarioId });
            });

            // Anotações da competição: apagar a competição leva as anotações dela junto.
            modelBuilder.Entity<AnotacaoCompeticao>(entity =>
            {
                entity.HasOne(a => a.Competicao).WithMany()
                    .HasForeignKey(a => a.CompeticaoId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(a => new { a.CompeticaoId, a.UsuarioId });
            });

            modelBuilder.Entity<JogadorTransferencias>()
                .HasOne(t => t.Jogador).WithOne().HasForeignKey<JogadorTransferencias>(t => t.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            // Transferências: apagar time/jogo não apaga o histórico (FK vira null);
            // apagar o jogador remove as transferências dele junto.
            modelBuilder.Entity<Transferencia>(entity =>
            {
                entity.HasOne(t => t.Jogador).WithMany().HasForeignKey(t => t.JogadorId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(t => t.TimeOrigem).WithMany().HasForeignKey(t => t.TimeOrigemId)
                    .OnDelete(DeleteBehavior.SetNull);
                // Destino nulo = aposentadoria, então apagar o time só limpa a FK.
                entity.HasOne(t => t.TimeDestino).WithMany().HasForeignKey(t => t.TimeDestinoId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(t => t.Jogo).WithMany().HasForeignKey(t => t.JogoId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(t => t.Usuario).WithMany().HasForeignKey(t => t.UsuarioId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(t => t.Data);
            });

            // Fases declaradas de uma competição — apagar a competição apaga as fases.
            modelBuilder.Entity<CompeticaoFase>(entity =>
            {
                entity.HasOne(f => f.Competicao).WithMany(c => c.Fases)
                    .HasForeignKey(f => f.CompeticaoId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Curiosidades do pós-jogo já gravadas como anotação — uma por chave por
            // jogo por usuário (ver CuriosidadeRegistrada).
            modelBuilder.Entity<CuriosidadeRegistrada>(entity =>
            {
                entity.HasIndex(c => new { c.UsuarioId, c.JogoId, c.Chave }).IsUnique();
                entity.HasOne(c => c.Jogo).WithMany()
                    .HasForeignKey(c => c.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(c => c.Usuario).WithMany()
                    .HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            });

            // Palpites do simulador — um por jogo por usuário (salvar de novo sobrescreve).
            modelBuilder.Entity<SimulacaoJogoUsuario>(entity =>
            {
                entity.HasIndex(s => new { s.UsuarioId, s.JogoId }).IsUnique();
                // Consulta da tela e do "limpar simulação": tudo de um usuário na temporada.
                entity.HasIndex(s => new { s.UsuarioId, s.CompeticaoId, s.Temporada });

                entity.HasOne(s => s.Jogo).WithMany()
                    .HasForeignKey(s => s.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(s => s.Usuario).WithMany()
                    .HasForeignKey(s => s.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            });

            // Jogadas desenhadas na prancheta tática (modal Jogadas de /Jogos/Analisar).
            modelBuilder.Entity<Jogada>(entity =>
            {
                // Lista do modal: as jogadas do usuário naquele jogo (os dois times).
                entity.HasIndex(j => new { j.UsuarioId, j.JogoId });
                // Arsenal de /Times/Details: tudo que o usuário já desenhou para o time.
                entity.HasIndex(j => new { j.UsuarioId, j.TimeId });

                entity.Property(j => j.Nome).HasMaxLength(80);
                entity.Property(j => j.Descricao).HasMaxLength(400);

                entity.HasOne(j => j.Jogo).WithMany()
                    .HasForeignKey(j => j.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(j => j.Usuario).WithMany()
                    .HasForeignKey(j => j.UsuarioId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(j => j.Time).WithMany()
                    .HasForeignKey(j => j.TimeId).OnDelete(DeleteBehavior.Cascade);
            });

            // 🔹 Link público de análise (/analise/{token})
            modelBuilder.Entity<AnaliseCompartilhada>(entity =>
            {
                // Token é a chave de acesso da página pública — busca por ele em
                // todo request anônimo, e dois links nunca podem colidir.
                entity.HasIndex(a => a.Token).IsUnique();
                entity.Property(a => a.Token).HasMaxLength(64);
                // Tela "meus links": lista os links de um jogo do usuário.
                entity.HasIndex(a => new { a.UsuarioId, a.JogoId });

                // Apagar o jogo ou o usuário derruba o link junto — sem dono ou
                // sem jogo a página pública não teria o que mostrar.
                entity.HasOne(a => a.Jogo).WithMany()
                    .HasForeignKey(a => a.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(a => a.Usuario).WithMany()
                    .HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            });

            // 🔹 Blog público (/blog)
            modelBuilder.Entity<BlogPost>(entity =>
            {
                // Slug é a URL pública do post — único e imutável após publicado.
                entity.HasIndex(p => p.Slug).IsUnique();
                // Query da listagem pública: WHERE status='Publicado' ORDER BY publicadoem DESC.
                entity.HasIndex(p => new { p.Status, p.PublicadoEm });
                // String no banco ("Rascunho"/"Publicado"...) — legível em SQL manual.
                entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

                // Excluir usuário NÃO pode apagar posts públicos silenciosamente:
                // Restrict faz a exclusão do usuário falhar enquanto ele tiver posts
                // (tratado com mensagem amigável em Account/ExcluirUsuario).
                entity.HasOne(p => p.Autor).WithMany()
                    .HasForeignKey(p => p.AutorId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.Categoria).WithMany(c => c.Posts)
                    .HasForeignKey(p => p.CategoriaId)
                    .OnDelete(DeleteBehavior.SetNull);

                // Vínculos opcionais com o domínio: apagar jogo/time/jogador não
                // apaga o post, só desfaz o vínculo.
                entity.HasOne(p => p.Jogo).WithMany()
                    .HasForeignKey(p => p.JogoId).OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(p => p.Time).WithMany()
                    .HasForeignKey(p => p.TimeId).OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(p => p.Jogador).WithMany()
                    .HasForeignKey(p => p.JogadorId).OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<BlogCategoria>().HasIndex(c => c.Slug).IsUnique();
            modelBuilder.Entity<BlogTag>().HasIndex(t => t.Slug).IsUnique();

            modelBuilder.Entity<BlogPostTag>(entity =>
            {
                entity.HasKey(pt => new { pt.PostId, pt.TagId });
                entity.HasOne(pt => pt.Post).WithMany(p => p.Tags)
                    .HasForeignKey(pt => pt.PostId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(pt => pt.Tag).WithMany(t => t.Posts)
                    .HasForeignKey(pt => pt.TagId).OnDelete(DeleteBehavior.Cascade);
            });

            // Craque da partida: uma coroa por jogo POR usuário. O índice único é o que
            // garante isso — o recálculo apaga e regrava a linha, e duas requisições
            // concorrentes (salvar nota e abrir a análise, por exemplo) tentariam gravar
            // a mesma eleição duas vezes. Apagar o jogo, o jogador ou o usuário leva a
            // coroa junto: ela não sobrevive a nenhum dos três.
            modelBuilder.Entity<CartaoOficialTime>(entity =>
            {
                entity.HasOne(c => c.Competicao).WithMany()
                    .HasForeignKey(c => c.CompeticaoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(c => c.Time).WithMany()
                    .HasForeignKey(c => c.TimeId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(c => new { c.CompeticaoId, c.Temporada, c.TimeId }).IsUnique();
            });

            modelBuilder.Entity<CraqueDaPartida>(entity =>
            {
                entity.HasOne(c => c.Jogo).WithMany()
                    .HasForeignKey(c => c.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(c => c.Jogador).WithMany()
                    .HasForeignKey(c => c.JogadorId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(c => c.Usuario).WithMany()
                    .HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(c => new { c.JogoId, c.UsuarioId }).IsUnique();
                // O relatório conta craques por jogador dentro de um recorte de jogos.
                entity.HasIndex(c => new { c.UsuarioId, c.JogadorId });
            });

            // Indisponíveis do jogo (aba Pré-jogo). A lista é reescrita a cada busca
            // de escalação — ver ApiFootballService.AtualizarIndisponiveisAsync.
            modelBuilder.Entity<JogoIndisponivel>(entity =>
            {
                entity.ToTable("jogosindisponiveis");
                entity.HasKey(e => e.Id);

                entity.HasOne(e => e.Jogo).WithMany()
                    .HasForeignKey(e => e.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Time).WithMany()
                    .HasForeignKey(e => e.TimeId).OnDelete(DeleteBehavior.Cascade);

                // Restrict, e não Cascade: apagar um jogador do cadastro não pode levar
                // junto o registro de que ele desfalcou uma partida — o fato é do jogo.
                entity.HasOne(e => e.Jogador).WithMany()
                    .HasForeignKey(e => e.JogadorId).OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.JogoId);
            });

            // Marcação por vídeo: cada tecla apertada em /MarcacaoVideo/Marcar.
            modelBuilder.Entity<MarcacaoVideo>(entity =>
            {
                // A tela carrega a linha do tempo inteira do jogo de um usuário.
                entity.HasIndex(m => new { m.UsuarioId, m.JogoId });
                // A consolidação e o histórico agrupam por jogadora dentro do jogo.
                entity.HasIndex(m => new { m.JogoId, m.JogadorId });

                entity.Property(m => m.AcaoId).HasMaxLength(40);

                entity.HasOne(m => m.Jogo).WithMany()
                    .HasForeignKey(m => m.JogoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(m => m.Usuario).WithMany()
                    .HasForeignKey(m => m.UsuarioId).OnDelete(DeleteBehavior.Cascade);
                // Cascade também no jogador: a marcação só existe para dizer o que
                // AQUELA jogadora fez. Sem ela o registro não significa nada.
                entity.HasOne(m => m.Jogador).WithMany()
                    .HasForeignKey(m => m.JogadorId).OnDelete(DeleteBehavior.Cascade);
            });

            CampeonatosModelConfig.Configurar(modelBuilder);

            // 🔹 Converte nomes de tabelas e colunas para minúsculas
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
            {
                entity.SetTableName(entity.GetTableName()?.ToLower());
                foreach (var property in entity.GetProperties())
                {
                    property.SetColumnName(property.GetColumnName()?.ToLower());
                }
            }

            // 🔹 Seed inicial de nacionalidades
            modelBuilder.Entity<Nacionalidade>().HasData(
                new Nacionalidade { Id = 1, Nome = "Brasil" },
                new Nacionalidade { Id = 2, Nome = "Argentina" },
                new Nacionalidade { Id = 3, Nome = "França" },
                new Nacionalidade { Id = 4, Nome = "Alemanha" },
                new Nacionalidade { Id = 5, Nome = "Itália" },
                new Nacionalidade { Id = 6, Nome = "Espanha" },
                new Nacionalidade { Id = 7, Nome = "Portugal" },
                new Nacionalidade { Id = 8, Nome = "Uruguai" },
                new Nacionalidade { Id = 9, Nome = "Chile" },
                new Nacionalidade { Id = 10, Nome = "Paraguai" },
                new Nacionalidade { Id = 11, Nome = "Bolívia" },
                new Nacionalidade { Id = 12, Nome = "Peru" },
                new Nacionalidade { Id = 13, Nome = "Equador" },
                new Nacionalidade { Id = 14, Nome = "Colômbia" },
                new Nacionalidade { Id = 15, Nome = "Venezuela" },
                new Nacionalidade { Id = 16, Nome = "Guiana" },
                new Nacionalidade { Id = 17, Nome = "Suriname" }
            );
        }

    }
}
