using ControleFutebolWeb.Helpers;
using Xunit;
using static ControleFutebolWeb.Helpers.GolsSofridosHelper;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class GolsSofridosHelperTests
    {
        [Fact]
        public void Jogo_inteiro_leva_o_placar_mesmo_sem_a_lista_de_gols() =>
            Assert.Equal(3, Calcular([new(1, 90, true, 0)], 3, [])![1]);

        [Fact]
        public void Nao_mexe_quando_a_fonte_ja_fecha_com_o_placar()
        {
            Assert.Null(Calcular([new(1, 90, true, 2)], 2, [10, 20]));
            Assert.Null(Calcular([new(1, 90, true, 0)], 0, []));
            Assert.Null(Calcular([new(1, 90, true, 2)], 1, [10])); // nunca diminui
        }

        [Fact]
        public void Troca_de_goleiro_divide_pelo_minuto()
        {
            // O reserva vem primeiro na lista: a ordem é a da escalação, não a de leitura.
            var r = Calcular([new(2, 20, false, 0), new(1, 70, true, 0)], 3, [33, 70, 78])!;
            Assert.Equal(2, r[1]);
            Assert.Equal(1, r[2]);
        }

        [Fact]
        public void Goleiro_sozinho_em_parte_do_jogo_so_leva_os_gols_do_seu_tempo()
        {
            Assert.Equal(1, Calcular([new(1, 60, true, 0)], 2, [15, 80])![1]);
            Assert.Equal(1, Calcular([new(1, 30, false, 0)], 2, [15, 80])![1]);
        }

        [Fact]
        public void Sem_todos_os_minutos_nao_chuta_quem_levou()
        {
            Assert.Null(Calcular([new(1, 70, true, 0), new(2, 20, false, 0)], 2, [33]));
            Assert.Null(Calcular([new(1, 60, true, 0)], 2, [15]));
            Assert.Null(Calcular([], 2, [15, 20]));
        }
    }
}
