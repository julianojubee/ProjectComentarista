// Página da competição (/Competicoes/Detalhes): abas, jogos por rodada, tabela em casa e
// fora e fase do mata-mata.
(function () {
    const $ = id => document.getElementById(id);
    const todos = (sel, raiz) => [...(raiz || document).querySelectorAll(sel)];
    const marcar = (botoes, escolhido) => botoes.forEach(b => b.setAttribute('aria-pressed', String(b === escolhido)));

    // ── Abas ──────────────────────────────────────────────────────────────
    // A aba fica no endereço (#jogos): sobrevive a recarregar, trocar a temporada e voltar.
    const abas = todos('.cd-tab-btn');
    if (!abas.length) return;
    const inicial = (abas.find(b => b.classList.contains('active')) || abas[0]).dataset.tab;

    function mostrarAba(nome) {
        if (!abas.some(b => b.dataset.tab === nome)) nome = inicial;
        abas.forEach(b => {
            const ativa = b.dataset.tab === nome;
            b.classList.toggle('active', ativa);
            if (ativa) b.setAttribute('aria-current', 'true'); else b.removeAttribute('aria-current');
            // Só a faixa de abas rola; scrollIntoView moveria a página também
            if (ativa) b.parentNode.scrollLeft = b.offsetLeft - b.parentNode.offsetLeft - 60;
        });
        todos('.cd-panel').forEach(p => { p.style.display = p.id === 'cd-panel-' + nome ? '' : 'none'; });
    }
    abas.forEach(b => b.addEventListener('click', () => {
        const nome = b.dataset.tab;
        history.replaceState(null, '', nome === inicial ? location.pathname + location.search : '#' + nome);
        mostrarAba(nome);
    }));
    window.addEventListener('hashchange', () => mostrarAba(location.hash.slice(1)));

    // ── Jogos por rodada ──────────────────────────────────────────────────
    const jogos = $('cdJogos');
    const rodadas = todos('.cd-rodada', jogos || document.createElement('div'));
    if (rodadas.length) {
        const rodada = $('cdRodada'), clube = $('cdClube'), nav = jogos.querySelector('.cd-jogos-nav');
        const mostrarJogos = () => {
            const time = clube.value, atual = rodada.selectedIndex;
            jogos.classList.toggle('por-clube', !!time);
            nav.hidden = !!time;
            todos('.cd-jogo', jogos).forEach(j => { j.hidden = !!time && !j.dataset.times.split(' ').includes(time); });
            todos('.cd-dia', jogos).forEach(d => { d.hidden = !d.querySelector('.cd-jogo:not([hidden])'); });
            rodadas.forEach((r, i) => { r.hidden = time ? !r.querySelector('.cd-dia:not([hidden])') : i !== atual; });
            todos('[data-passo]', nav).forEach(b => {
                const destino = atual + Number(b.dataset.passo);
                b.disabled = destino < 0 || destino >= rodadas.length;
            });
        };
        rodada.addEventListener('change', mostrarJogos);
        clube.addEventListener('change', mostrarJogos);
        todos('[data-passo]', nav).forEach(b => b.addEventListener('click', () => {
            rodada.selectedIndex += Number(b.dataset.passo);
            mostrarJogos();
        }));
        mostrarJogos();
    }

    // ── Tabela geral, em casa e fora ──────────────────────────────────────
    todos('[data-recorte-tabela]').forEach(escolha => {
        const tabela = escolha.nextElementSibling;
        const linhas = todos('.cd-row', tabela);
        const botoes = todos('button', escolha);
        const cabecalho = tabela.querySelector('.cd-cols');

        function preencher(linha, d) {
            const el = nome => linha.querySelector(`[data-v="${nome}"]`);
            ['pos', 'j', 'v', 'e', 'd', 'gp', 'pts'].forEach(n => { el(n).textContent = d[n]; });
            el('sg').textContent = (d.sg > 0 ? '+' : '') + d.sg;
            el('sg').className = 'cd-sg ' + (d.sg > 0 ? 'pos' : d.sg < 0 ? 'neg' : '');
            el('aprov').textContent = d.aprov + '%';
            linha.querySelector('.cd-aprov').title = `Aproveitamento: ${d.aprov}% dos pontos disputados`;
            linha.querySelector('.cd-aprov-bar div').style.width = d.aprov + '%';
            el('pts').classList.toggle('lider', d.pos === 1);
            el('forma').replaceChildren(...[...d.forma].map(letra => {
                const i = document.createElement('i');
                i.className = letra.toLowerCase();
                i.textContent = letra;
                return i;
            }));
        }

        botoes.forEach(b => b.addEventListener('click', () => {
            const recorte = b.dataset.recorte;
            marcar(botoes, b);
            tabela.classList.toggle('recorte', recorte !== 'geral');
            const dados = linhas.map(l => ({ l, d: JSON.parse(l.dataset[recorte]) })).sort((a, c) => a.d.pos - c.d.pos);
            dados.forEach(({ l, d }) => preencher(l, d));
            cabecalho.after(...dados.map(x => x.l));
        }));
    });

    // ── Fase do mata-mata ─────────────────────────────────────────────────
    todos('[data-fases]').forEach(escolha => {
        const chave = escolha.nextElementSibling;
        const colunas = todos('.cd-mm-fase-col', chave);
        const botoes = todos('button', escolha);
        botoes.forEach(b => b.addEventListener('click', () => {
            const fase = b.dataset.fase;
            marcar(botoes, b);
            chave.classList.toggle('uma-fase', fase !== 'todas');
            colunas.forEach((c, i) => c.classList.toggle('ativa', String(i) === fase));
        }));
    });

    mostrarAba(location.hash.slice(1));
})();
