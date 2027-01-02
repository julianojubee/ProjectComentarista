// Tela /DiretorEsportivo: botão "Observar" dos cartões.
(function () {
    'use strict';

    function pintar(botao, marcado) {
        botao.setAttribute('aria-pressed', marcado);
        botao.querySelector('span').textContent = marcado ? 'Na lista' : 'Observar';
    }

    // Resumo do que está marcado, no mesmo texto que o servidor monta.
    const ligas = document.getElementById('de-ligas'), paises = document.getElementById('de-paises');
    function marcados(grupo) { return Array.from(grupo.querySelectorAll('input:checked'), i => i.dataset.nome); }
    function resumo(grupo) {
        const nomes = marcados(grupo);
        return !nomes.length ? grupo.dataset.vazio : nomes.length > 3 ? nomes.length + ' ' + grupo.dataset.plural : nomes.join(', ');
    }
    function resumir() {
        paises.querySelector('[data-resumo]').textContent = resumo(paises);
        // Nacionalidade vale para qualquer liga: as competições marcadas deixam de contar.
        ligas.querySelector('[data-resumo]').textContent = marcados(paises).length ? 'qualquer uma, pela nacionalidade' : resumo(ligas);
    }
    [ligas, paises].forEach(function (grupo) {
        if (!grupo) return;
        grupo.addEventListener('change', resumir);
        grupo.querySelector('[data-limpar]').addEventListener('click', function () {
            grupo.querySelectorAll('input:checked').forEach(i => { i.checked = false; });
            resumir();
        });
    });
    if (ligas) {
        // Voltar pelo navegador devolve as marcas que estavam antes.
        window.addEventListener('pageshow', resumir);
        const semAcento = t => t.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
        const busca = document.getElementById('de-achar-pais');
        busca.addEventListener('input', function () {
            const termo = semAcento(busca.value);
            paises.querySelectorAll('label').forEach(l => { l.hidden = !semAcento(l.textContent).includes(termo); });
        });
        // Enter na busca enviaria o formulário.
        busca.addEventListener('keydown', e => { if (e.key === 'Enter') e.preventDefault(); });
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
