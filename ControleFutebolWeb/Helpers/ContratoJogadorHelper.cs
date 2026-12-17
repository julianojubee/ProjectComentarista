namespace ControleFutebolWeb.Helpers
{
    public enum SituacaoContrato
    {
        /// <summary>Mais de 6 meses pela frente: cor normal.</summary>
        Normal,
        /// <summary>Até 6 meses para acabar: amarelo, já pode assinar pré-contrato.</summary>
        Acabando,
        /// <summary>Até 1 mês para acabar: vermelho.</summary>
        NoFim,
        /// <summary>Data já passou: vermelho.</summary>
        Encerrado
    }

    /// <summary>Faixas de cor e tempo restante da tela /Contratos.</summary>
    public static class ContratoJogadorHelper
    {
        /// <summary>"Contrato até" ou, para quem está emprestado, "Emprestado por Atlético Mineiro até".</summary>
        public static string Rotulo(string? emprestadoPor, DateOnly fim, DateOnly hoje) =>
            emprestadoPor == null ? (fim < hoje ? "Contrato encerrado em" : "Contrato até")
            : fim < hoje ? $"Empréstimo ({emprestadoPor}) encerrado em" : $"Emprestado por {emprestadoPor} até";

        // O contrato vale até o fim do dia da data: no próprio dia ainda não encerrou.
        public static SituacaoContrato Situacao(DateOnly fim, DateOnly hoje) =>
            fim < hoje ? SituacaoContrato.Encerrado
            : fim <= hoje.AddMonths(1) ? SituacaoContrato.NoFim
            : fim <= hoje.AddMonths(6) ? SituacaoContrato.Acabando
            : SituacaoContrato.Normal;

        /// <summary>"Encerrado", "Acaba hoje", "15 dias", "6 meses e 14 dias", "1 ano e 2 meses".</summary>
        public static string TempoRestante(DateOnly fim, DateOnly hoje)
        {
            if (fim < hoje) return "Encerrado";
            if (fim == hoje) return "Acaba hoje";

            var meses = (fim.Year - hoje.Year) * 12 + fim.Month - hoje.Month;
            if (hoje.AddMonths(meses) > fim) meses--;
            var dias = fim.DayNumber - hoje.AddMonths(meses).DayNumber;

            // A partir de 1 ano os dias não dizem nada.
            var (maior, menor) = meses >= 12
                ? (Contar(meses / 12, "ano", "anos"), Contar(meses % 12, "mês", "meses"))
                : (Contar(meses, "mês", "meses"), Contar(dias, "dia", "dias"));

            return maior == null ? menor! : menor == null ? maior : $"{maior} e {menor}";
        }

        private static string? Contar(int n, string singular, string plural) =>
            n == 0 ? null : $"{n} {(n == 1 ? singular : plural)}";
    }
}
