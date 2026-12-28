// Página do clube (/Times/Details): abas, filtros da campanha e edição da escalação.
// Usa do script da página: usados, dragJogador, dropEscalacao.
(function () {
    const $ = id => document.getElementById(id);
    const todos = (sel, raiz) => [...(raiz || document).querySelectorAll(sel)];

    // ── Abas ──────────────────────────────────────────────────────────────
    // A aba fica no endereço (#jogos): sobrevive a recarregar, salvar e voltar.
    const abas = todos('.td-abas [data-aba]');
    const comFiltro = ['resumo', 'jogos'];

    function mostrarAba(nome) {
        if (!abas.some(b => b.dataset.aba === nome)) nome = 'resumo';
        abas.forEach(b => {
            const ativa = b.dataset.aba === nome;
            b.classList.toggle('ativa', ativa);
            if (ativa) b.setAttribute('aria-current', 'true'); else b.removeAttribute('aria-current');
            // Só a faixa de abas rola; scrollIntoView moveria a página também
            if (ativa) b.parentNode.scrollLeft = b.offsetLeft - b.parentNode.offsetLeft - 60;
        });
        todos('.td-painel').forEach(p => { p.hidden = p.dataset.painel !== nome; });
        if ($('tdFiltros')) $('tdFiltros').hidden = !comFiltro.includes(nome);
        if (nome === 'elenco' || nome === 'escalacao') posicionarElenco(nome);
        if (nome === 'estatisticas') window.montarPainelElenco?.();
    }
    const abaDoEndereco = () => location.hash === '#painel-elenco-stats' ? 'estatisticas' : location.hash.slice(1);
    function irPara(nome) {
        history.replaceState(null, '', nome === 'resumo' ? location.pathname + location.search : '#' + nome);
        mostrarAba(nome);
    }
    abas.forEach(b => b.addEventListener('click', () => irPara(b.dataset.aba)));
    window.addEventListener('hashchange', () => mostrarAba(abaDoEndereco()));

    todos('.td-sub [data-sub]').forEach(b => b.addEventListener('click', () => {
        todos('.td-sub [data-sub]').forEach(x => {
            x.setAttribute('aria-pressed', String(x === b));
            $(x.dataset.sub).hidden = x !== b;
        });
    }));

    // ── Filtros ───────────────────────────────────────────────────────────
    const RECORTES = window.TIME_CAMPANHAS || [];
    const limite = id => id === 'tdFuturos' ? 5 : 20; // poucos futuros, para os resultados ficarem perto do topo
    const filtro = { temporada: Number($('tdTemporada')?.value) || 0, comp: '' };
    const ultimaTemporada = Math.max(0, ...RECORTES.map(r => r.temporada));
    const abertas = new Set(); // listas em que a pessoa pediu para ver tudo

    const recorte = (temporada, comp) => RECORTES.find(r => r.temporada === temporada && r.competicao === comp);

    function preencher(raiz, c) {
        const valor = { ...c, gols: `${c.golsPro}–${c.golsContra}`, aproveitamento: c.aproveitamento + '%' };
        todos('[data-c]', raiz).forEach(el => { el.textContent = valor[el.dataset.c]; });
    }

    function textoRecorte() {
        const { temporada, comp } = filtro;
        const unica = $('tdTemporada') ? 0 : RECORTES.find(r => r.temporada > 0)?.temporada || 0;
        const ano = window.TIME_ROTULOS?.[temporada || unica]; // "2026" ou "2026/27"
        if (comp) return ano ? `${comp} ${ano}` : `${comp}, todas as temporadas`;
        return ano ? `Todas as competições de ${ano}` : 'Todas as temporadas e competições';
    }

    // Jogo marcado de uma temporada que ainda não começou aparece junto com a mais recente:
    // sem jogos realizados, ela não está no filtro.
    const daTemporada = t => !filtro.temporada || t === filtro.temporada ||
        (filtro.temporada === ultimaTemporada && t > ultimaTemporada);

    // Linhas da lista que passam no filtro, na ordem da tela
    const filtradas = lista => lista
        ? todos('.ctd-partida', lista).filter(l =>
            daTemporada(Number(l.dataset.temporada)) &&
            (!filtro.comp || l.dataset.comp === filtro.comp))
        : [];

    function atualizarLista(id) {
        const lista = $(id);
        if (!lista) return 0;
        const visiveis = filtradas(lista);
        const mostrar = new Set(abertas.has(id) ? visiveis : visiveis.slice(0, limite(id)));
        todos('.ctd-partida', lista).forEach(l => { l.hidden = !mostrar.has(l); });
        lista.hidden = visiveis.length === 0;
        const botao = document.querySelector(`[data-lista="${id}"]`);
        botao.hidden = visiveis.length <= limite(id);
        botao.textContent = abertas.has(id) ? `Mostrar só ${limite(id)}` : `Ver todos os ${visiveis.length} jogos`;
        return visiveis.length;
    }

    function copiar(origem, destino, quantas) {
        if (!$(destino)) return 0;
        const linhas = filtradas($(origem)).slice(0, quantas).map(l => {
            const copia = l.cloneNode(true);
            copia.hidden = false;
            return copia;
        });
        $(destino).replaceChildren(...linhas);
        return linhas.length;
    }

    // ── Evolução mês a mês ────────────────────────────────────────────────
    const MESES = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];
    let graficoEvo = null;
    let modoEvo = 'acumulado'; // ou 'mes'
    const plural = (n, um, varios) => `${n} ${n === 1 ? um : varios}`;

    // Valor escrito no gráfico: no fim da curva, ou em cima de cada barra quando cabem.
    const rotulosEvo = {
        id: 'rotulosEvo',
        afterDatasetsDraw(chart) {
            const pontos = chart.getDatasetMeta(0).data;
            const valores = chart.data.datasets[0].data;
            const { ctx } = chart;
            ctx.save();
            ctx.fillStyle = chart.options.color;
            ctx.font = "700 14px 'Barlow', Arial, sans-serif";
            ctx.textAlign = 'center';
            ctx.textBaseline = 'bottom';
            pontos.forEach((p, i) => {
                const mostrar = chart.config.type === 'line' ? i === pontos.length - 1 : pontos.length <= 12;
                if (mostrar) ctx.fillText(valores[i], p.x, p.y - 8);
            });
            ctx.restore();
        }
    };

    function desenharEvolucao() {
        if (!$('tdEvolucao')) return;
        const meses = recorte(filtro.temporada, filtro.comp)?.meses || [];
        $('tdEvolucao').hidden = meses.length === 0;
        graficoEvo?.destroy();
        graficoEvo = null;
        if (!meses.length) return;

        const variosAnos = meses[0].ano !== meses[meses.length - 1].ano;
        const nome = m => MESES[m.mes - 1] + (variosAnos ? `/${String(m.ano).slice(2)}` : '');
        const acumulado = modoEvo === 'acumulado';
        const valores = meses.map(m => acumulado ? m.acumulado : m.total.pontos);

        $('tdEvoRecorte').textContent = textoRecorte();
        todos('[data-evo]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.evo === modoEvo)));
        $('tdEvoLinhas').replaceChildren(...meses.map(m => {
            const linha = document.createElement('tr');
            const c = m.total;
            [nome(m), c.jogos, c.vitorias, c.empates, c.derrotas, c.pontos, c.jogos ? c.aproveitamento + '%' : '–', m.acumulado]
                .forEach((valor, i) => {
                    const celula = document.createElement(i ? 'td' : 'th');
                    if (!i) celula.scope = 'row';
                    celula.textContent = valor;
                    linha.append(celula);
                });
            return linha;
        }));

        const canvas = $('tdEvoCanvas');
        canvas.setAttribute('aria-label', (acumulado ? 'Pontos acumulados' : 'Pontos em cada mês') +
            ': ' + meses.map((m, i) => `${nome(m)} ${valores[i]}`).join(', '));
        if (!window.Chart) return;

        const estilo = getComputedStyle(document.querySelector('.ctd'));
        const cor = token => estilo.getPropertyValue(token).trim();
        const fonte = { family: "'Barlow', Arial, sans-serif", size: 13 };
        graficoEvo = new Chart(canvas, {
            type: acumulado ? 'line' : 'bar',
            data: {
                labels: meses.map(nome),
                datasets: [{
                    data: valores,
                    borderColor: cor('--gold-ink'),
                    backgroundColor: cor('--gold-ink'),
                    ...(acumulado
                        ? { borderWidth: 2, pointRadius: meses.length > 24 ? 0 : 4, pointHoverRadius: 6, borderJoinStyle: 'round' }
                        : { maxBarThickness: 24, borderRadius: 4 })
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                animation: false,
                color: cor('--text-strong'),
                layout: { padding: { top: 26, right: 14 } },
                interaction: { mode: 'index', intersect: false },
                scales: {
                    x: { grid: { display: false }, border: { color: cor('--line') }, ticks: { color: cor('--text-muted'), font: fonte, maxRotation: 0, autoSkipPadding: 10 } },
                    y: { beginAtZero: true, grid: { color: cor('--line') }, border: { display: false }, ticks: { color: cor('--text-muted'), font: fonte, precision: 0, maxTicksLimit: 6 } }
                },
                plugins: {
                    legend: { display: false },
                    tooltip: {
                        displayColors: false,
                        titleFont: fonte,
                        bodyFont: fonte,
                        callbacks: {
                            title: itens => { const m = meses[itens[0].dataIndex]; return `${MESES[m.mes - 1]}/${m.ano}`; },
                            label: item => {
                                const m = meses[item.dataIndex], c = m.total;
                                const total = `Acumulado: ${plural(m.acumulado, 'ponto', 'pontos')}`;
                                if (!c.jogos) return ['Sem jogos no mês', total];
                                return [
                                    `${plural(c.pontos, 'ponto', 'pontos')} em ${plural(c.jogos, 'jogo', 'jogos')} (${c.aproveitamento}%)`,
                                    `${c.vitorias}V ${c.empates}E ${c.derrotas}D`,
                                    total
                                ];
                            }
                        }
                    }
                }
            },
            plugins: [rotulosEvo]
        });
    }

    todos('[data-evo]').forEach(b => b.addEventListener('click', () => { modoEvo = b.dataset.evo; desenharEvolucao(); }));
    window.addEventListener('site-theme-change', desenharEvolucao); // o canvas não acompanha os tokens do tema

    function aplicarFiltros() {
        // Competição que não existe na temporada escolhida volta para "Todas"
        if (filtro.comp && !recorte(filtro.temporada, filtro.comp)) filtro.comp = '';
        const r = recorte(filtro.temporada, filtro.comp);
        if (!r) return;

        todos('.td-comps [data-comp]').forEach(b => {
            const dela = recorte(filtro.temporada, b.dataset.comp);
            b.hidden = !dela;
            if (dela) b.querySelector('small').textContent = dela.total.jogos;
            b.setAttribute('aria-pressed', String(b.dataset.comp === filtro.comp));
        });

        if ($('tdCampanha')) {
            preencher($('tdCampanha'), r.total);
            todos('.td-barra [data-b]').forEach(s => { s.style.flexGrow = r.total[s.dataset.b]; });
            $('tdRecorte').textContent = textoRecorte();
            preencher(document.querySelector('[data-lado="casa"]'), r.casa);
            preencher(document.querySelector('[data-lado="fora"]'), r.fora);
        }

        desenharEvolucao();

        const n = atualizarLista('ctd-resultados');
        if ($('tdQtdResultados')) $('tdQtdResultados').textContent = `${n} ${n === 1 ? 'jogo' : 'jogos'}`;
        if ($('tdFuturosBloco')) $('tdFuturosBloco').hidden = atualizarLista('tdFuturos') === 0;

        copiar('ctd-resultados', 'tdUltimos', 6);
        if ($('tdProximosBloco')) $('tdProximosBloco').hidden = copiar('tdFuturos', 'tdProximos', 3) === 0;
        if ($('tdVerJogos')) {
            $('tdVerJogos').hidden = n <= 6;
            $('tdVerJogos').textContent = `Ver todos os ${n} jogos`;
        }
    }

    $('tdTemporada')?.addEventListener('change', e => { filtro.temporada = Number(e.target.value); aplicarFiltros(); });
    todos('.td-comps [data-comp]').forEach(b => b.addEventListener('click', () => { filtro.comp = b.dataset.comp; aplicarFiltros(); }));
    todos('[data-lista]').forEach(b => b.addEventListener('click', () => {
        const id = b.dataset.lista;
        if (!abertas.delete(id)) abertas.add(id);
        atualizarLista(id);
    }));
    $('tdVerJogos')?.addEventListener('click', () => {
        irPara('jogos');
        document.querySelector('.td-abas').scrollIntoView({ block: 'nearest' });
    });

    // ── Edição da escalação ───────────────────────────────────────────────
    const painelEsc = $('tdEscalacao');
    const campo = $('campo');
    const DICA = $('tdDica').textContent;
    let escolhida = null; // índice da posição tocada
    const editando = () => painelEsc.classList.contains('editando');
    const slot = i => campo.querySelector(`.posicao-drop[data-index="${i}"]`);
    const campoJogador = i => $(`escalacao_${i}__JogadorId`);

    // A mesma lista serve à aba Elenco e à edição: muda de lugar conforme a aba.
    function posicionarElenco(aba) {
        const lugar = aba === 'escalacao' && editando() ? $('tdElencoEdicao') : $('tdElencoLugar');
        if ($('tdElenco').parentNode !== lugar) lugar.append($('tdElenco'));
    }

    function escolher(i) {
        escolhida = i;
        todos('.posicao-drop', campo).forEach(p => p.classList.toggle('escolhida', p.dataset.index === String(i)));
        if (i === null) { $('tdDica').textContent = DICA; return; }
        const nome = slot(i).querySelector('.player-name')?.textContent.trim();
        $('tdDica').textContent = nome
            ? `Escolha na lista quem entra no lugar de ${nome}, ou clique em outra posição para trocar os dois.`
            : 'Escolha na lista quem entra nesta posição.';
    }

    // Troca os jogadores de duas posições; o rótulo (1º span) fica com a posição.
    function trocar(a, b) {
        const partes = i => [...slot(i).children].slice(1);
        const [pa, pb] = [partes(a), partes(b)];
        slot(a).append(...pb);
        slot(b).append(...pa);
        [campoJogador(a).value, campoJogador(b).value] = [campoJogador(b).value, campoJogador(a).value];
    }

    function colocar(linha) {
        const id = linha.id.replace('jogador-', '');
        const onde = todos('.posicao-drop', campo).map(p => p.dataset.index).find(i => campoJogador(i).value === id);
        if (escolhida === null) {
            $('tdDica').textContent = 'Clique primeiro na posição do campo; depois, em quem entra nela.';
            return;
        }
        if (onde !== undefined) {
            if (onde !== escolhida) trocar(onde, escolhida);
        } else {
            linha.ondragstart({ dataTransfer: { setData() { } } });
            dropEscalacao({ preventDefault() { }, stopPropagation() { } }, escolhida);
        }
        escolher(null);
        if (innerWidth <= 1100) campo.scrollIntoView({ block: 'nearest' });
    }

    function entrarEdicao() {
        painelEsc.classList.add('editando');
        todos('.posicao-drop', campo).forEach(p => { p.tabIndex = 0; p.setAttribute('role', 'button'); });
        if (!painelEsc.hidden) posicionarElenco('escalacao');
    }

    campo.addEventListener('click', e => {
        const alvo = e.target.closest('.posicao-drop');
        if (!editando() || !alvo) return;
        const i = alvo.dataset.index;
        if (escolhida === null) {
            escolher(i);
            if (innerWidth <= 1100) $('tdDica').scrollIntoView({ block: 'center' });
        } else {
            if (escolhida !== i) trocar(escolhida, i);
            escolher(null);
        }
    });
    campo.addEventListener('keydown', e => {
        if (e.key !== 'Enter' && e.key !== ' ') return;
        if (!editando() || !e.target.classList.contains('posicao-drop')) return;
        e.preventDefault();
        e.target.click();
    });
    $('listaJogadores').addEventListener('click', e => {
        const linha = e.target.closest('.jogador-row');
        if (!linha || $('tdElenco').parentNode !== $('tdElencoEdicao')) return;
        e.preventDefault(); // o nome é um link para as estatísticas
        colocar(linha);
    });
    // Fora da edição nada se arrasta
    document.addEventListener('dragstart', e => {
        if (e.target.closest?.('.jogador-row, .posicao-drop') && (!editando() || painelEsc.hidden)) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    // Os dois botões só existem para o admin: a escalação padrão é de todos.
    $('tdEditar')?.addEventListener('click', entrarEdicao);
    $('tdCancelar')?.addEventListener('click', () => location.reload());

    // ── Início ────────────────────────────────────────────────────────────
    if (painelEsc.dataset.vazia === '1') entrarEdicao(); // campo vazio já abre pronto para montar
    aplicarFiltros();
    mostrarAba(abaDoEndereco());
})();
