using System.Text.Json;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// De-para de um torneio que só o Flashscore cobre (wwwroot/data/flashscore-{slug}.json),
    /// apontado pelo link "flashscore:{slug}" da competição. Diz a página do torneio no
    /// Flashscore, o campeonato na FPF (súmulas, quando o torneio é paulista) e qual
    /// time de cada fonte é qual time da base. Feito à mão: time que não está aqui
    /// não é criado por ninguém.
    /// </summary>
    public sealed class DeParaFlashscore
    {
        public DeParaCompeticaoFs? Competicao { get; set; }
        public List<DeParaTimeFs> Times { get; set; } = new();

        public static string Caminho(string webRoot, string slug) =>
            Path.Combine(webRoot, "data", $"flashscore-{slug}.json");

        public static async Task<DeParaFlashscore?> LerAsync(
            string webRoot, string? linkCompeticao, CancellationToken ct = default)
        {
            var slug = FlashscoreService.SlugDaCompeticao(linkCompeticao);
            if (slug == null) return null;

            var caminho = Caminho(webRoot, slug);
            if (!File.Exists(caminho)) return null;

            return JsonSerializer.Deserialize<DeParaFlashscore>(
                await File.ReadAllTextAsync(caminho, ct),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }

        /// <summary>
        /// O time da base: pelo idApi da api-football quando o time existe lá (mesmo id
        /// em dev e produção); senão pelo nome que o script de carga cadastrou.
        /// </summary>
        public static Task<Time?> TimeAsync(FutebolContext context, DeParaTimeFs? dp, CancellationToken ct = default)
        {
            if (dp is { IdApi: > 0 })
                return context.Times.OrderBy(x => x.Id).FirstOrDefaultAsync(x => x.IdApi == dp.IdApi, ct);
            if (!string.IsNullOrWhiteSpace(dp?.NomeBase))
                return context.Times.OrderBy(x => x.Id).FirstOrDefaultAsync(x => x.Nome == dp.NomeBase, ct);
            return Task.FromResult<Time?>(null);
        }
    }

    public sealed class DeParaCompeticaoFs
    {
        public string? UrlFlashscore { get; set; }

        /// <summary>Campeonato na Federação Paulista, para buscar as súmulas. Null = torneio sem súmula da FPF.</summary>
        public DeParaFpf? Fpf { get; set; }
    }

    /// <summary>
    /// Súmulas do campeonato na Federação Paulista: a pasta dos PDFs numerados
    /// ("https://conteudo.fpf.org.br/sumulas/2026/38128/", categoria 38 + campeonato 128,
    /// ids de futebolpaulista.com.br/Handlers/Competicoes/ListarTodosCampeonatosExercicio.ashx).
    /// </summary>
    public sealed class DeParaFpf
    {
        public string? Sumulas { get; set; }
    }

    public sealed class DeParaTimeFs
    {
        public string IdFlashscore { get; set; } = "";
        public string? NomeBase { get; set; }
        public int? IdApi { get; set; }

        /// <summary>Nome do time na tabela e na súmula da FPF ("Red Bull Bragantino").</summary>
        public string? NomeFpf { get; set; }
    }
}
