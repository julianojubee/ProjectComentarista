/* Organização da tela /Jogos/Analisar: abas, modo de edição, jogador selecionado
   e menus. Carregado depois de analisar.js, de quem usa as funções e o estado
   (eventosJogo, usados, dragData, dropEscalacao…): os dois são scripts clássicos
   e dividem o mesmo escopo global.

   Estado no .an-root, lido pelo analisar-tela.css:
     .editando            escalação aberta para arrastar, com o elenco à direita
     data-lado            time mostrado no celular e no elenco (casa | vis) */

const anRoot = document.querySelector('.an-root');

// ── Abas ───────────────────────────────────────────────────────────────────
function mostrarAbaAnalise(aba) {
    const estatisticas = aba === 'estatisticas';
    document.getElementById('anEscal').hidden = estatisticas;
    document.getElementById('painelEstatisticas').style.display = estatisticas ? '' : 'none';
    [['abaEscalacao', !estatisticas], ['abaEstatisticas', estatisticas]].forEach(([id, ativa]) => {
        const b = document.getElementById(id);
        b.classList.toggle('ativa', ativa);
        b.setAttribute('aria-pressed', String(ativa));
    });
}

// ── Time mostrado (celular e lista do elenco) ──────────────────────────────
function ladoAtual() { return anRoot.dataset.lado; }

function mostrarLado(lado) {
    anRoot.dataset.lado = lado;
    document.querySelectorAll('.an-troca-time button, .an-elenco-times button').forEach(b =>
        b.setAttribute('aria-pressed', String(b.dataset.lado === lado)));
}

function restaurarCoresCamisa() {
    document.querySelectorAll('.jog-cor-camisa').forEach(inp => anResetCorCamisa(inp.dataset.lado, inp));
}

// ── Modo de edição ─────────────────────────────────────────────────────────
// Fora dele o campo é só leitura: ninguém tira um jogador do lugar sem querer.
let escalacaoAntes = '';

function fotografarEscalacao() {
    return new URLSearchParams(new FormData(formPrincipal)).toString();
}

function entrarEdicao() {
    if (anRoot.classList.contains('editando')) return;
    escalacaoAntes = fotografarEscalacao();
    anRoot.classList.add('editando');
    atualizarFoco();
}

function cancelarEdicao() {
    if (fotografarEscalacao() !== escalacaoAntes) {
        if (!confirm('Descartar as mudanças na escalação?')) return;
        // Recarregar é o jeito seguro de desfazer: devolve campo, reservas e listas
        salvarScrollEscalacao();
        location.assign(location.pathname + location.search);
        return;
    }
    anRoot.classList.remove('editando');
    atualizarFoco();
}

// ── Jogador selecionado ────────────────────────────────────────────────────
// Guarda o id, e não o elemento: arrastar e substituir trocam o HTML dos slots.
// Posição vazia (só na edição) é guardada pelo index do slot.
let selecao = null; // { lado, id } | { lado, index }

function idNoSlot(slot) { return hiddenJogadorDoSlot(slot.dataset.index)?.value || ''; }

function slotDoJogador(lado, id) {
    return Array.from(document.querySelectorAll(`.posicao-drop[data-campo="${lado}"]`))
        .find(s => s.dataset.temjogador !== '0' && idNoSlot(s) === String(id))
        || Array.from(document.querySelectorAll(`.posicao-drop[data-campo="${lado}"]`))
            .find(s => idNoSlot(s) === String(id));
}

function reservaDoJogador(lado, id) {
    const banco = document.getElementById(lado === 'casa' ? 'bancoCasa' : 'bancoVisitante');
    return banco?.querySelector(`.reserva-card[data-jogador-id="${id}"]`) || null;
}

function elementoSelecionado() {
    if (!selecao) return null;
    if (selecao.index) return slotPorIndex(selecao.index);
    return slotDoJogador(selecao.lado, selecao.id) || reservaDoJogador(selecao.lado, selecao.id);
}

function selecionar(nova) {
    const igual = selecao && nova && selecao.id === nova.id && selecao.index === nova.index;
    selecao = igual ? null : nova;
    if (selecao) mostrarLado(selecao.lado);
    atualizarSelecao();
}

function atualizarSelecao() {
    document.querySelectorAll('.an-root .selecionado').forEach(el => el.classList.remove('selecionado'));
    const el = elementoSelecionado();
    if (!el) selecao = null;
    else el.classList.add('selecionado');
    atualizarCartao();
}

document.addEventListener('click', ev => {
    if (modoSeta || !ev.target.closest) return;
    if (ev.target.closest('.btn-avaliar, .btn-info-jogador, .rem-btn')) return;

    const slot = ev.target.closest('.an-root .posicao-drop');
    if (slot) {
        const lado = slot.dataset.campo;
        const id = idNoSlot(slot);
        if (id) selecionar({ lado, id });
        else if (podeEditarCampo()) selecionar({ lado, index: slot.dataset.index });
        return;
    }

    // Edição sem arrastar (celular, teclado): com um lugar do campo selecionado,
    // clicar em alguém do elenco ou das reservas do mesmo time põe a pessoa lá.
    const reserva = ev.target.closest('.an-root .reserva-card');
    const linha = ev.target.closest('.an-elenco .jogador-row:not(.expulso)');
    if (!reserva && !linha) return;
    const lado = (reserva || linha).closest('#bancoCasa, #listaCasa') ? 'casa' : 'vis';
    const id = reserva ? reserva.dataset.jogadorId : linha.id.replace(`jogador-${lado}-`, '');
    const destino = anRoot.classList.contains('editando') ? slotSelecionado(lado) : null;

    if (destino && !(linha && ev.target.closest('.player-circle'))) { // o número da lista abre a edição dele
        ev.preventDefault(); // o nome na lista é link para o perfil
        colocarNoSlot(lado, id, destino.dataset.index);
        selecionar(null);
    } else if (reserva) {
        selecionar({ lado, id });
    }
});

document.addEventListener('keydown', ev => {
    if (ev.key !== 'Enter' && ev.key !== ' ') return;
    if (!ev.target.matches?.('.posicao-drop, .reserva-card')) return;
    ev.preventDefault();
    ev.target.click();
});

function slotSelecionado(lado) {
    const el = selecao?.lado === lado ? elementoSelecionado() : null;
    return el?.classList.contains('posicao-drop') ? el : null;
}

// Mesmo caminho do arrastar: quem sai volta para as reservas (se quem entra veio
// de lá) ou para o elenco.
function colocarNoSlot(lado, id, index) {
    const dados = dadosDoJogador(lado, id);
    draggingPosicao = false;
    dragData = { jogadorId: String(id), jogadorNome: dados.nome, jogadorNumero: dados.numero, camisaUrl: '', time: lado };
    dropEscalacao({ preventDefault() { }, stopPropagation() { } }, index);
    slotPorIndex(index).dataset.temjogador = '1';
    dragData = {};
    atualizarFoco();
}

// Depois de soltar um jogador o HTML dos slots mudou: refaz anel, bolas e cartão
document.addEventListener('drop', () => setTimeout(() => { marcarGolsNoCampo(); atualizarSelecao(); atualizarFoco(); }, 0), true);

function atualizarFoco() {
    const editando = podeEditarCampo();
    document.querySelectorAll('.an-root .posicao-drop, .an-root .reserva-card').forEach(el => {
        const vazio = el.classList.contains('posicao-drop') && !idNoSlot(el);
        if (vazio && !editando) { el.removeAttribute('tabindex'); el.removeAttribute('role'); el.removeAttribute('aria-label'); return; }
        el.tabIndex = 0;
        el.setAttribute('role', 'button');
        el.setAttribute('aria-label', vazio ? `Posição vazia: ${el.dataset.posicao || ''}`
            : (el.querySelector('.player-name, .reserva-nome')?.textContent.trim() || 'Jogador'));
        if (el.classList.contains('posicao-drop')) el.draggable = editando;
    });
}

// ── Bolas nos autores dos gols ─────────────────────────────────────────────
function marcarGolsNoCampo() {
    document.querySelectorAll('.an-root .gol-badge').forEach(el => el.remove());
    const porJogador = new Map();
    eventosJogo.filter(e => e.tipo === 'gol' && e.jogadorId).forEach(e => {
        const g = porJogador.get(e.jogadorId) || { gols: 0, contra: 0 };
        if (e.isContra) g.contra++; else g.gols++;
        porJogador.set(e.jogadorId, g);
    });
    porJogador.forEach((g, id) => {
        const slot = slotDoJogador('casa', id) || slotDoJogador('vis', id);
        if (!slot) return;
        const bola = document.createElement('span');
        bola.className = 'gol-badge';
        bola.innerHTML = '<svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="7" fill="#fff" stroke="#111" stroke-width="1.4"/>' +
            '<path fill="#111" d="m8 4.6 3.3 2.4-1.3 3.9H6L4.7 7z"/></svg>' + (g.gols + g.contra > 1 ? `${g.gols + g.contra}&nbsp;` : '');
        bola.title = [g.gols ? `${g.gols} ${g.gols > 1 ? 'gols' : 'gol'}` : '', g.contra ? 'gol contra' : ''].filter(Boolean).join(' e ');
        slot.appendChild(bola);
    });
}

window.aoMudarEventos = function () { marcarGolsNoCampo(); atualizarCartao(); };

// ── Cartão do jogador ──────────────────────────────────────────────────────
function dadosDoJogador(lado, id) {
    const el = slotDoJogador(lado, id) || reservaDoJogador(lado, id);
    const linha = document.getElementById(`jogador-${lado}-${id}`);
    return {
        nome: el?.querySelector('.player-name, .reserva-nome')?.textContent.trim() || linha?.dataset.nome || '?',
        numero: (el?.querySelector('.player-num') || el?.querySelector('.player-circle') || linha?.querySelector('.player-circle'))?.textContent.trim() || '',
    };
}

function lancesDoJogador(id, slot) {
    const lances = [];
    eventosJogo.forEach(e => {
        const min = `aos ${e.minuto}${e.acrescimo > 0 ? '+' + e.acrescimo : ''} min`;
        if (e.jogadorId === id) {
            lances.push({
                gol: e.isContra ? `Gol contra ${min}` : `Gol ${min}`,
                amarelo: `Cartão amarelo ${min}`,
                vermelho: `Cartão vermelho ${min}`,
                substituicao: `Entrou ${min}${e.nomeSaiu ? ' no lugar de ' + e.nomeSaiu : ''}`,
                penaltiPerdido: `Pênalti perdido ${min}`,
            }[e.tipo]);
        } else if (e.saiuId === id) lances.push(`Saiu ${min}. Entrou ${e.nomeJogador}`);
    });
    if (slot?.querySelector('.capitao-badge')) lances.push('Capitão');
    if (slot?.querySelector('.craque-badge')) lances.push('Craque do jogo');
    return lances.filter(Boolean);
}

function atualizarCartao() {
    const cartao = document.getElementById('anCartao');
    const el = elementoSelecionado();
    if (!el || !selecao?.id) {
        cartao.classList.add('vazio');
        cartao.innerHTML = '<p>Clique num jogador para ver os lances dele, avaliar, substituir ou registrar um evento.</p>';
        return;
    }

    const { lado, id } = selecao;
    const idNum = parseInt(id, 10);
    const titular = el.classList.contains('posicao-drop');
    const { nome, numero } = dadosDoJogador(lado, id);
    const time = lado === 'casa' ? ANALISAR.timeCasaNome : ANALISAR.timeVisitanteNome;
    const nota = titular ? calcularNotaFinalJogador(avaliacoes[idNum], idNum) : null;
    const lances = lancesDoJogador(idNum, titular ? el : null);
    // Na aba Final está em campo quem terminou o jogo, titular ou não
    const papel = titular ? (faseEscalacaoAtual === 'INICIAL' ? 'titular' : 'em campo') : 'reserva';

    cartao.classList.remove('vazio');
    cartao.innerHTML = `
        <div class="an-cartao-topo">
            <span class="player-circle player-circle-${lado}">${escHtml(numero)}</span>
            <div><h2>${escHtml(nome)}</h2><span>${escHtml(time)}, ${papel}</span></div>
            <span data-info></span>
        </div>
        ${lances.length ? `<ul class="an-cartao-lances">${lances.map(l => `<li>${escHtml(l)}</li>`).join('')}</ul>` : ''}
        <div class="an-cartao-botoes">
            <button type="button" class="an-btn" data-acao="gol">Gol</button>
            <button type="button" class="an-btn" data-acao="amarelo">Cartão</button>
            <button type="button" class="an-btn" data-acao="trocar">${titular ? 'Substituir' : 'Colocar em campo'}</button>
            ${titular ? `<button type="button" class="an-btn" data-acao="avaliar">${nota == null ? 'Avaliar' : 'Nota ' + nota.toFixed(1).replace('.', ',')}</button>` : ''}
        </div>
        <a class="an-link" href="/Jogadores/Estatisticas/${idNum}">Ver a ficha do jogador</a>`;

    // Os mesmos números do ℹ do campo, com alvo de toque maior
    if (DADOS_JOGADORES?.[idNum]) cartao.querySelector('[data-info]').replaceWith(criarBotaoInfo(idNum));

    cartao.querySelectorAll('[data-acao]').forEach(b => b.addEventListener('click', ev => {
        const acao = b.dataset.acao;
        if (acao === 'avaliar') abrirAvaliacao(idNum, nome, el.dataset.posicaoFull || el.dataset.posicao || '', ev);
        else if (acao === 'trocar') { ev.stopPropagation(); mostrarTroca(lado, id, titular); }
        else abrirModalEvento(acao, lado, idNum);
    }));
}
window.atualizarCartao = atualizarCartao;

// Escolher quem entra (ou quem sai, partindo de um reserva) sem arrastar. A troca
// abre a edição: ela só vale depois do Salvar.
function mostrarTroca(lado, id, titular) {
    const cartao = document.getElementById('anCartao');
    const { nome } = dadosDoJogador(lado, id);
    const doBanco = Array.from((document.getElementById(lado === 'casa' ? 'bancoCasa' : 'bancoVisitante') || document.createElement('i'))
        .querySelectorAll('.reserva-card')).map(c => c.dataset.jogadorId);
    const doElenco = Array.from(document.querySelectorAll(`#${lado === 'casa' ? 'listaCasa' : 'listaVisitante'} .jogador-row:not(.usado):not(.expulso)`))
        .map(tr => tr.id.replace(`jogador-${lado}-`, ''));
    const emCampo = Array.from(document.querySelectorAll(`.posicao-drop[data-campo="${lado}"]`)).map(idNoSlot).filter(Boolean);
    const candidatos = titular ? [...doBanco, ...doElenco] : emCampo;

    cartao.innerHTML = `
        <h2 class="an-troca-titulo">${titular ? `Quem entra no lugar de ${escHtml(nome)}?` : `${escHtml(nome)} entra no lugar de quem?`}</h2>
        ${candidatos.length ? '' : '<p>Ninguém disponível.</p>'}
        <ul class="an-troca-lista">${candidatos.map(c => {
            const d = dadosDoJogador(lado, c);
            return `<li><button type="button" data-id="${escAttr(c)}"><span class="player-circle player-circle-${lado}">${escHtml(d.numero)}</span>${escHtml(d.nome)}</button></li>`;
        }).join('')}</ul>
        <button type="button" class="an-link" data-voltar>Voltar</button>`;

    cartao.querySelector('[data-voltar]').addEventListener('click', atualizarCartao);
    cartao.querySelectorAll('[data-id]').forEach(b => b.addEventListener('click', () => {
        const entra = titular ? b.dataset.id : id;
        const slot = slotDoJogador(lado, titular ? id : b.dataset.id);
        if (!slot) return;
        entrarEdicao();
        colocarNoSlot(lado, entra, slot.dataset.index);
        selecao = { lado, id: String(entra) };
        marcarGolsNoCampo();
        atualizarSelecao();
    }));
}

// ── Menus (Exibição e Mais) ────────────────────────────────────────────────
document.addEventListener('click', ev => {
    document.querySelectorAll('.an-menu[open]').forEach(m => {
        if (!m.contains(ev.target) || ev.target.closest('button.an-menu-item[type="button"]')) m.open = false;
    });
});
document.addEventListener('keydown', ev => {
    if (ev.key !== 'Escape') return;
    const aberto = document.querySelector('.an-menu[open]');
    if (aberto) { aberto.open = false; aberto.querySelector('summary').focus(); }
});

// ── Início ─────────────────────────────────────────────────────────────────
mostrarLado('casa');
marcarGolsNoCampo();
// Campo vazio: a única coisa a fazer é montar, então já abre editando
if (!Array.from(document.querySelectorAll('.an-root .posicao-drop')).some(idNoSlot)) entrarEdicao();
atualizarFoco();
