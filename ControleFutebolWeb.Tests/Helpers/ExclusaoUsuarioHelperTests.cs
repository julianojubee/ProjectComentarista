using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class ExclusaoUsuarioHelperTests
    {
        // Tabela nova com FK para o usuário sem cascade volta a travar a exclusão da
        // conta: ou ganha cascade, ou entra no ExclusaoUsuarioHelper e nesta lista.
        [Fact]
        public void Fk_de_usuario_sem_cascade_so_as_tratadas_na_exclusao()
        {
            // Só o modelo é lido; nenhuma conexão é aberta.
            using var ctx = new FutebolContext(new DbContextOptionsBuilder<FutebolContext>()
                .UseNpgsql("Host=127.0.0.1;Database=sem_conexao").Options);

            var semCascade = ctx.Model.GetEntityTypes()
                .SelectMany(e => e.GetForeignKeys())
                .Where(fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser)
                          && fk.DeleteBehavior != DeleteBehavior.Cascade)
                .Select(fk => fk.DeclaringEntityType.ClrType.Name)
                .OrderBy(n => n, StringComparer.Ordinal);

            Assert.Equal(new[]
            {
                "AnotacaoCompeticao", "AnotacaoJogador", "AnotacaoTime", "AnotacaoTreinador",
                "BlogPost",       // barra a exclusão de propósito
                "CriterioNota", "Escalacao", "Nota",
                "Transferencia",  // histórico de todos: fica, sem o autor
            }, semCascade);
        }
    }
}
