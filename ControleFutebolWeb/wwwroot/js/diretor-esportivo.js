// Tela /DiretorEsportivo: botão "Observar" dos cartões.
(function () {
    'use strict';

    function pintar(botao, marcado) {
        botao.setAttribute('aria-pressed', marcado);
        botao.querySelector('span').textContent = marcado ? 'Na lista' : 'Observar';
    }

    // Resumo das competições marcadas, no mesmo texto que o servidor monta.
    const ligas = document.getElementById('de-ligas');
    function resumir() {
        const nomes = Array.from(ligas.querySelectorAll('input:checked'), i => i.dataset.nome);
        document.getElementById('de-ligas-texto').textContent =
            !nomes.length ? 'todas' : nomes.length > 3 ? nomes.length + ' competições' : nomes.join(', ');
    }
    if (ligas) {
        ligas.addEventListener('change', resumir);
        // Voltar pelo navegador devolve as marcas que estavam antes.
        window.addEventListener('pageshow', resumir);
        document.getElementById('de-ligas-limpar').addEventListener('click', function () {
            ligas.querySelectorAll('input:checked').forEach(i => { i.checked = false; });
            resumir();
        });
    }

    document.addEventListener('click', function (e) {
        const botao = e.target.closest('.de-observar');
        if (!botao || botao.disabled) return;

        // O mesmo jogador pode estar no plano e nas opções da posição.
        const iguais = document.querySelectorAll('.de-observar[data-jogador="' + botao.dataset.jogador + '"]');
        const marcar = botao.getAttribute('aria-pressed') !== 'true';
        if (!marcar && botao.dataset.comentado === 'true'
            && !confirm('Remover da lista? O comentário também será apagado.')) return;

        iguais.forEach(b => { b.disabled = true; });
        fetch('/DiretorEsportivo/Observar', {
            method: 'POST',
            headers: { 'RequestVerificationToken': document.querySelector('meta[name="csrf-token"]').content },
            body: new URLSearchParams({ jogadorId: botao.dataset.jogador, marcar: marcar, nota: botao.dataset.nota })
        }).then(r => {
            // Sessão vencida: o login responde 200 com a página dele, não é sucesso.
            if (r.status !== 204) throw new Error('HTTP ' + r.status);
            iguais.forEach(b => { pintar(b, marcar); b.dataset.comentado = 'false'; });
        }).catch(() => alert('Não foi possível salvar. Atualize a página e tente de novo.'))
            .finally(() => iguais.forEach(b => { b.disabled = false; }));
    });
})();
