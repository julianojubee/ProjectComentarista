/* Tier list de /creators/tier-list, em dois modos:

   Tier list — faixas com nome e cor; arrasta-se o item para a faixa, ou toca-se
   no item e depois na faixa (celular e teclado).
   Às cegas  — sorteia N itens e mostra um por vez; quem foi posto numa posição
   não muda mais de lugar (só com Desfazer).

   Os itens são os times da competição ou os jogadores de um elenco
   (/creators/selecao/elenco). Tudo fica no localStorage, por competição e
   temporada; nada vai para o servidor.

   Item: { k: 't12' (time) ou 'j34' (jogador), nome, img }.
   Precisa de creators-arte.js antes. */

    const CT_CORES = ['#ff7b72', '#ffb057', '#ffe066', '#8fdc7a', '#7cc4ff', '#b9a5f5', '#f3a6d0', '#c9d3df'];
    const CT_MODELOS = {
        letras: ['S', 'A', 'B', 'C', 'D'],
        tabela: ['Título', 'Libertadores', 'Sul-Americana', 'Meio de tabela', 'Rebaixamento'],
        jogadores: ['Craque', 'Titular', 'Útil', 'Banco', 'Negociar'],
    };
    const CT_MAX_FAIXAS = 10, CT_MAX_DESFAZER = 60;

    let ctItens = [];        // os da fonte escolhida, na ordem da lista
    let ctFonteAtual = 'times';
    let ctVezFonte = 0;      // resposta atrasada de outro elenco é descartada
    let ctModo = 'tier';
    let ctFaixas = [];       // [{ nome, cor, itens: [item] }]
    let ctCegas = null;      // { fila: [item], postos: [item | null] }
    let ctEscolhido = null;  // item tocado, à espera da faixa
    let ctPilha = [];

    function ctEl(id) { return document.getElementById(id); }
    function ctEsc(s) {
        return String(s == null ? '' : s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }
    function ctNovas(nomes) {
        return nomes.map(function (n, i) { return { nome: n, cor: CT_CORES[i % CT_CORES.length], itens: [] }; });
    }

    // ── Guardar e desfazer ────────────────────────────────────────────────
    function ctFoto() { return JSON.stringify({ faixas: ctFaixas, cegas: ctCegas }); }

    // Toda mudança passa por aqui: guarda como estava, muda e redesenha
    function ctMudar(acao) {
        var antes = ctFoto();
        acao();
        if (ctFoto() !== antes) {
            ctPilha.push(antes);
            if (ctPilha.length > CT_MAX_DESFAZER) ctPilha.shift();
        }
        ctGuardar();
        ctDesenhar();
    }

    function ctDesfazer() {
        if (!ctPilha.length) return;
        var e = JSON.parse(ctPilha.pop());
        ctFaixas = e.faixas;
        ctCegas = e.cegas;
        ctEscolhido = null;
        ctGuardar();
        ctDesenhar();
    }

    function ctChave() { return 'crTier:' + ctEl('ctPalco').dataset.chave; }

    function ctGuardar() {
        try {
            localStorage.setItem(ctChave(), JSON.stringify({ faixas: ctFaixas, cegas: ctCegas, modo: ctModo, fonte: ctFonteAtual }));
        } catch (e) { /* aba privada ou navegador cheio */ }
    }

    function ctRestaurar() {
        var g = null;
        try { g = JSON.parse(localStorage.getItem(ctChave()) || 'null'); } catch (e) { g = null; }
        ctFaixas = g && Array.isArray(g.faixas) && g.faixas.length ? g.faixas : ctNovas(CT_MODELOS.letras);
        ctCegas = g && g.cegas && Array.isArray(g.cegas.postos) ? g.cegas : null;
        ctModo = g && g.modo === 'cegas' ? 'cegas' : 'tier';
        return g && g.fonte ? String(g.fonte) : 'times';
    }

    // ── De onde vêm os itens ──────────────────────────────────────────────
    async function ctTrocarFonte(fonte, abrindo) {
        var vez = ++ctVezFonte;
        ctFonteAtual = fonte || 'times';
        ctEscolhido = null;
        ctItens = [];
        if (ctFonteAtual === 'times') {
            ctItens = JSON.parse(ctEl('ctTimes').textContent).map(function (t) { return { k: 't' + t.id, nome: t.nome, img: t.img || '' }; });
        } else {
            ctEl('ctBanco').innerHTML = '<p class="ct-dica">Carregando o elenco...</p>';
            try {
                var resp = await fetch('/creators/selecao/elenco?time=' + encodeURIComponent(ctFonteAtual));
                if (!resp.ok) throw new Error();
                var d = await resp.json();
                if (vez !== ctVezFonte) return;
                ctItens = d.jogadores.map(function (j) { return { k: 'j' + j.id, nome: j.nome, img: j.foto || '' }; });
            } catch (e) {
                if (vez !== ctVezFonte) return;
                ctDesenhar();
                ctEl('ctBanco').innerHTML = '<p class="ct-dica">Não deu para carregar o elenco. Escolha o time de novo.</p>';
                return;
            }
        }
        // Às cegas sorteia da fonte: trocou a fonte, sorteia outra vez
        if (ctModo === 'cegas' && (!abrindo || !ctCegas)) { ctSortear(); return; }
        ctGuardar();
        ctDesenhar();
    }

    // ── Modo tier list ────────────────────────────────────────────────────
    function ctNasFaixas() {
        var ks = {};
        ctFaixas.forEach(function (f) { f.itens.forEach(function (i) { ks[i.k] = true; }); });
        return ks;
    }

    function ctTirarDasFaixas(k) {
        var item = null;
        ctFaixas.forEach(function (f) {
            f.itens = f.itens.filter(function (i) { if (i.k === k) item = i; return i.k !== k; });
        });
        return item;
    }

    function ctAchar(k) {
        var todos = ctItens.concat.apply(ctItens, ctFaixas.map(function (f) { return f.itens; }));
        return todos.find(function (i) { return i.k === k; }) || null;
    }

    // antes: chave do item que fica à direita do solto (null = no fim)
    function ctPorNaFaixa(k, n, antes) {
        var item = ctAchar(k);
        if (!item || !ctFaixas[n] || antes === k) return;
        ctEscolhido = null;
        ctMudar(function () {
            ctTirarDasFaixas(k);
            var lista = ctFaixas[n].itens, i = antes ? lista.findIndex(function (o) { return o.k === antes; }) : -1;
            lista.splice(i < 0 ? lista.length : i, 0, item);
        });
    }

    function ctDevolver(k) {
        ctEscolhido = null;
        ctMudar(function () { ctTirarDasFaixas(k); });
    }

    // Um modelo troca os nomes e as cores; quem já está classificado continua na
    // faixa de mesma ordem, e as que sobram juntam-se à última.
    function ctAplicarModelo(nome) {
        ctEl('ctModelo').value = '';
        if (!CT_MODELOS[nome]) return;
        ctMudar(function () {
            var novas = ctNovas(CT_MODELOS[nome]);
            ctFaixas.forEach(function (f, i) {
                var destino = novas[Math.min(i, novas.length - 1)];
                destino.itens = destino.itens.concat(f.itens);
            });
            ctFaixas = novas;
        });
    }

    function ctNovaFaixa() {
        if (ctFaixas.length >= CT_MAX_FAIXAS) { ctAviso('O limite é de ' + CT_MAX_FAIXAS + ' faixas.'); return; }
        ctMudar(function () { ctFaixas.push({ nome: 'Nova', cor: CT_CORES[ctFaixas.length % CT_CORES.length], itens: [] }); });
        var nomes = document.querySelectorAll('.ct-faixa-nome');
        nomes[nomes.length - 1].select();
    }

    function ctMexerFaixa(n, passo) {
        var para = n + passo;
        if (para < 0 || para >= ctFaixas.length) return;
        ctMudar(function () { ctFaixas.splice(para, 0, ctFaixas.splice(n, 1)[0]); });
    }

    function ctTirarFaixa(n) {
        if (ctFaixas.length <= 2) { ctAviso('A tier list precisa de pelo menos duas faixas.'); return; }
        ctMudar(function () { ctFaixas.splice(n, 1); });
    }

    function ctLimpar() {
        ctEscolhido = null;
        ctMudar(function () { ctFaixas.forEach(function (f) { f.itens = []; }); });
    }

    // ── Modo às cegas ─────────────────────────────────────────────────────
    function ctTrocarModo(modo) {
        ctModo = modo;
        ctEscolhido = null;
        if (modo === 'cegas' && !ctCegas) { ctSortear(); return; }
        ctGuardar();
        ctDesenhar();
    }

    function ctSortear() {
        ctMudar(function () {
            var saco = ctItens.slice();
            for (var i = saco.length - 1; i > 0; i--) {
                var j = Math.floor(Math.random() * (i + 1)), t = saco[i];
                saco[i] = saco[j]; saco[j] = t;
            }
            var total = Math.min(parseInt(ctEl('ctTotal').value, 10), saco.length);
            ctCegas = { fila: saco.slice(0, total), postos: new Array(total).fill(null) };
        });
    }

    function ctPorNaPosicao(n) {
        if (!ctCegas || !ctCegas.fila.length || ctCegas.postos[n]) return;
        ctMudar(function () { ctCegas.postos[n] = ctCegas.fila.shift(); });
        var livre = document.querySelector('.ct-posto button');
        if (livre) livre.focus({ preventScroll: true });
    }

    // ── Desenhar ──────────────────────────────────────────────────────────
    // Sem foto: as três primeiras letras do último nome ("M. Dutu" → "Dut")
    function ctSigla(nome) { return nome.trim().split(/\s+/).pop().slice(0, 3); }

    function ctMioloHtml(i) {
        var time = i.k[0] === 't';
        var falta = '<b class="ct-sem-img">' + ctEsc(ctSigla(i.nome)) + '</b>';
        return (i.img ? '<img src="' + ctEsc(i.img) + '" alt="" draggable="false" onerror="this.hidden = true; this.nextElementSibling.hidden = false">' +
                falta.replace('<b ', '<b hidden ') : falta) +
            (time ? '' : '<span>' + ctEsc(i.nome) + '</span>');
    }

    function ctItemHtml(i) {
        return '<button type="button" class="ct-item' + (i.k[0] === 't' ? '' : ' ct-jogador') + '" data-k="' + ctEsc(i.k) + '"' +
            ' aria-pressed="' + (ctEscolhido === i.k) + '" aria-label="' + ctEsc(i.nome) + '" title="' + ctEsc(i.nome) + '">' + ctMioloHtml(i) + '</button>';
    }

    function ctDesenhar() {
        var foco = document.activeElement && document.activeElement.dataset ? document.activeElement.dataset.k : null;
        var palco = ctEl('ctPalco');
        palco.dataset.modo = ctModo;
        palco.classList.toggle('ct-escolhendo', !!ctEscolhido);
        document.querySelectorAll('.ct-modos button').forEach(function (b) {
            b.setAttribute('aria-pressed', String(b.dataset.modo === ctModo));
        });
        if (ctModo === 'tier') ctDesenharTier(); else ctDesenharCegas();
        ctEl('ctDesfazer').disabled = !ctPilha.length;
        var tem = ctFaixas.some(function (f) { return f.itens.length; });
        ctEl('ctLimpar').disabled = !tem;
        ctEl('ctGerar').disabled = ctModo === 'tier' ? !tem : !(ctCegas && ctCegas.postos.some(Boolean));
        if (foco) { var el = palco.querySelector('[data-k="' + CSS.escape(foco) + '"]'); if (el) el.focus({ preventScroll: true }); }
    }

    function ctDesenharTier() {
        ctEl('ctQuadro').innerHTML = ctFaixas.map(function (f, n) {
            return '<div class="ct-faixa" data-n="' + n + '">' +
                '<div class="ct-rotulo" style="background:' + ctEsc(f.cor) + '">' +
                    '<textarea class="ct-faixa-nome" rows="1" maxlength="24" aria-label="Nome da faixa ' + (n + 1) + '" data-n="' + n + '">' + ctEsc(f.nome) + '</textarea>' +
                '</div>' +
                '<div class="ct-itens">' + f.itens.map(ctItemHtml).join('') +
                    '<button type="button" class="ct-aqui" data-n="' + n + '">Colocar aqui</button></div>' +
                '<div class="ct-faixa-acoes">' +
                    '<button type="button" aria-label="Subir faixa" title="Subir" onclick="ctMexerFaixa(' + n + ', -1)"' + (n ? '' : ' disabled') + '>↑</button>' +
                    '<button type="button" aria-label="Descer faixa" title="Descer" onclick="ctMexerFaixa(' + n + ', 1)"' + (n < ctFaixas.length - 1 ? '' : ' disabled') + '>↓</button>' +
                    '<input type="color" aria-label="Cor da faixa" title="Cor" value="' + ctEsc(f.cor) + '" data-n="' + n + '">' +
                    '<button type="button" aria-label="Remover faixa" title="Remover (os itens voltam para a lista)" onclick="ctTirarFaixa(' + n + ')">&times;</button>' +
                '</div></div>';
        }).join('');

        var postos = ctNasFaixas();
        var livres = ctItens.filter(function (i) { return !postos[i.k]; });
        var escolhido = ctEscolhido && ctAchar(ctEscolhido);
        ctEl('ctBanco').innerHTML =
            (escolhido ? '<div class="ct-mao"><span><b>' + ctEsc(escolhido.nome) + '</b>: toque na faixa</span>' +
                (postos[ctEscolhido] ? '<button type="button" onclick="ctDevolver(ctEscolhido)">Devolver à lista</button>' : '') +
                '<button type="button" onclick="ctEscolher(null)">Cancelar</button></div>' : '') +
            '<div class="ct-itens">' + livres.map(ctItemHtml).join('') + '</div>' +
            (livres.length ? '' : '<p class="ct-dica">' + (ctItens.length ? 'Todos classificados.' : 'Nada para classificar aqui. Escolha outra opção em Classificar.') + '</p>');
    }

    function ctDesenharCegas() {
        var c = ctCegas || { fila: [], postos: [] }, vez = c.fila[0];
        ctEl('ctQuadro').innerHTML = '<ol class="ct-postos">' + c.postos.map(function (i, n) {
            return '<li class="ct-posto"><b>' + (n + 1) + '</b>' + (i
                ? '<span class="ct-posto-img' + (i.k[0] === 't' ? '' : ' ct-jogador') + '">' + ctMioloHtml(i).replace(/<span>.*<\/span>$/, '') + '</span><span class="ct-posto-nome">' + ctEsc(i.nome) + '</span>'
                : '<button type="button" onclick="ctPorNaPosicao(' + n + ')" aria-label="Pôr na posição ' + (n + 1) + '"' + (vez ? '' : ' disabled') + '>Pôr aqui</button>') + '</li>';
        }).join('') + '</ol>';

        ctEl('ctBanco').innerHTML = vez
            ? '<div class="ct-vez" aria-live="polite"><span class="ct-vez-img' + (vez.k[0] === 't' ? '' : ' ct-jogador') + '">' + ctMioloHtml(vez).replace(/<span>.*<\/span>$/, '') + '</span>' +
                '<strong>' + ctEsc(vez.nome) + '</strong><span>' + (c.fila.length === 1 ? 'Último nome' : 'Faltam ' + c.fila.length) + '</span></div>'
            : '<p class="ct-dica">' + (c.postos.length ? 'Ranking completo. Gere a imagem ou sorteie de novo.' : 'Nada para sortear aqui. Escolha outra opção em Classificar.') + '</p>';
    }

    var ctAvisoTempo = null;
    function ctAviso(texto) {
        ctEl('ctAviso').textContent = texto;
        clearTimeout(ctAvisoTempo);
        ctAvisoTempo = setTimeout(function () { ctEl('ctAviso').textContent = ''; }, 4000);
    }

    function ctTelaCheia() {
        if (document.fullscreenElement) document.exitFullscreen().catch(function () { });
        else ctEl('ctPalco').requestFullscreen?.().catch(function () { });
    }

    function ctEscolher(k) { ctEscolhido = ctEscolhido === k ? null : k; ctDesenhar(); }

    // ── Arrastar (mouse e caneta) ─────────────────────────────────────────
    // No toque o gesto fica com a rolagem da página: lá se toca no item e na faixa.
    let ctArrasto = null; // { k, el, x, y, sombra }
    let ctIgnorarClique = false;

    function ctAlvo(x, y) {
        var el = document.elementFromPoint(x, y);
        if (!el || !el.closest) return null;
        var faixa = el.closest('.ct-faixa');
        if (!faixa) return el.closest('.ct-banco') ? { banco: true } : null;
        // Entra antes do primeiro item cujo meio está à direita do cursor, na mesma linha
        var antes = Array.prototype.find.call(faixa.querySelectorAll('.ct-item'), function (i) {
            var r = i.getBoundingClientRect();
            return i.dataset.k !== ctArrasto.k && (y < r.top || (y <= r.bottom && x < r.left + r.width / 2));
        });
        return { faixa: faixa, antes: antes ? antes.dataset.k : null };
    }

    function ctLargar() {
        if (!ctArrasto) return;
        if (ctArrasto.sombra) ctArrasto.sombra.remove();
        ctArrasto.el.classList.remove('ct-saindo');
        document.querySelectorAll('.ct-faixa.ct-sobre').forEach(function (f) { f.classList.remove('ct-sobre'); });
        ctArrasto = null;
    }

    function ctLigar() {
        var palco = ctEl('ctPalco');

        palco.addEventListener('pointerdown', function (ev) {
            ctIgnorarClique = false;
            var el = ev.target.closest('.ct-item');
            if (!el || ev.pointerType === 'touch' || ev.button !== 0) return;
            ctArrasto = { k: el.dataset.k, el: el, x: ev.clientX, y: ev.clientY, sombra: null };
        });
        document.addEventListener('pointermove', function (ev) {
            if (!ctArrasto) return;
            if (!ctArrasto.sombra) {
                if (Math.hypot(ev.clientX - ctArrasto.x, ev.clientY - ctArrasto.y) < 5) return;
                var r = ctArrasto.el.getBoundingClientRect();
                ctArrasto.sombra = ctArrasto.el.cloneNode(true);
                ctArrasto.sombra.classList.add('ct-sombra');
                ctArrasto.sombra.style.width = r.width + 'px';
                ctArrasto.sombra.style.height = r.height + 'px';
                palco.appendChild(ctArrasto.sombra); // dentro do palco: em tela cheia só ele aparece
                ctArrasto.el.classList.add('ct-saindo');
            }
            ctArrasto.sombra.style.left = ev.clientX + 'px';
            ctArrasto.sombra.style.top = ev.clientY + 'px';
            var alvo = ctAlvo(ev.clientX, ev.clientY);
            document.querySelectorAll('.ct-faixa').forEach(function (f) { f.classList.toggle('ct-sobre', !!alvo && alvo.faixa === f); });
        });
        document.addEventListener('pointerup', function (ev) {
            if (!ctArrasto) return;
            var k = ctArrasto.k, alvo = ctArrasto.sombra ? ctAlvo(ev.clientX, ev.clientY) : null;
            ctIgnorarClique = !!ctArrasto.sombra; // o clique que vem depois do arrasto não escolhe
            ctLargar();
            if (!alvo) return;
            if (alvo.banco) ctDevolver(k);
            else ctPorNaFaixa(k, Number(alvo.faixa.dataset.n), alvo.antes);
        });
        document.addEventListener('pointercancel', ctLargar);

        palco.addEventListener('click', function (ev) {
            if (ctIgnorarClique) { ctIgnorarClique = false; return; }
            if (ctModo !== 'tier') return;
            var item = ev.target.closest('.ct-item'), faixa = ev.target.closest('.ct-faixa');
            // Com um item na mão, tocar em outro já classificado põe na faixa dele
            if (ctEscolhido && faixa && !ev.target.closest('.ct-faixa-acoes, .ct-faixa-nome') && (!item || item.dataset.k !== ctEscolhido)) {
                ctPorNaFaixa(ctEscolhido, Number(faixa.dataset.n), item ? item.dataset.k : null);
            } else if (item) ctEscolher(item.dataset.k);
        });

        // Nome e cor da faixa: valem ao terminar, para virar um passo só do Desfazer
        palco.addEventListener('change', function (ev) {
            var n = Number(ev.target.dataset.n);
            if (ev.target.matches('.ct-faixa-nome')) ctMudar(function () { ctFaixas[n].nome = ev.target.value.replace(/\s+/g, ' ').trim() || ctFaixas[n].nome; });
            else if (ev.target.matches('.ct-faixa-acoes input[type="color"]')) ctMudar(function () { ctFaixas[n].cor = ev.target.value; });
        });
        palco.addEventListener('keydown', function (ev) {
            if (ev.target.matches('.ct-faixa-nome') && ev.key === 'Enter') { ev.preventDefault(); ev.target.blur(); }
        });
        document.addEventListener('keydown', function (ev) {
            if (ev.key === 'Escape') { if (ctArrasto) ctLargar(); else if (ctEscolhido) ctEscolher(null); return; }
            if (!(ev.ctrlKey || ev.metaKey) || ev.shiftKey || ev.key.toLowerCase() !== 'z') return;
            if (ev.target.closest && ev.target.closest('input, textarea, select, dialog')) return;
            ev.preventDefault();
            ctDesfazer();
        });
        document.addEventListener('fullscreenchange', function () {
            ctEl('ctTelaCheia').textContent = document.fullscreenElement ? 'Sair da tela cheia' : 'Tela cheia';
        });
    }

    // ── Imagem ────────────────────────────────────────────────────────────
    function ctAbrirArte() {
        var titulo = ctModo === 'cegas' ? 'Ranking às cegas' : 'Minha tier list';
        ctEl('crArteTitulo').defaultValue = titulo;
        var fora = 0, postos = ctNasFaixas();
        if (ctModo === 'tier') fora = ctItens.filter(function (i) { return !postos[i.k]; }).length;
        else fora = ctCegas.fila.length;
        crMostrarArte(titulo, !fora ? '' : fora === 1 ? 'Falta classificar 1. Ele fica de fora da imagem.'
            : 'Falta classificar ' + fora + '. Eles ficam de fora da imagem.');
    }

    function crNomeArquivo() { return crArquivo([ctModo === 'cegas' ? 'ranking' : 'tier-list', ctEl('ctPalco').dataset.competicao]); }

    // Elenco aberto: o nome do time diz mais que o da competição
    function ctSubtitulo() {
        var op = ctEl('ctFonte').selectedOptions[0];
        return ctFonteAtual === 'times' || !op ? ctEl('ctPalco').dataset.competicao : op.textContent.replace(/^Jogadores: /, '').trim();
    }

    function crAtualizarArte() {
        var prefs = crGuardarPrefs();
        var titulo = ctEl('crArteTitulo').value.trim() || crTituloPadrao();
        var faixas = ctModo === 'tier' ? ctFaixas
            : ctCegas.postos.map(function (i, n) { return { nome: String(n + 1), cor: CT_CORES[2], itens: i ? [i] : [] }; });
        var canvas = ctEl('crArteCanvas');
        canvas.setAttribute('aria-label', titulo + '. ' + faixas.map(function (f) {
            return f.nome + ': ' + (f.itens.map(function (i) { return i.nome; }).join(', ') || 'ninguém');
        }).join('. '));
        ctDesenharArte(canvas, {
            titulo: titulo, subtitulo: ctSubtitulo(), selo: ctModo === 'cegas' ? 'TOP ' + faixas.length : 'TIER',
            assinatura: prefs.assinatura, tema: prefs.tema, formato: prefs.formato, faixas: faixas, lista: ctModo === 'cegas',
        }).catch(function () { crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.'); });
    }

    async function ctDesenharArte(canvas, dados) {
        var vez = crComecarArte();
        var f = CR_FORMATOS[dados.formato], t = CR_TEMAS[dados.tema], claro = dados.tema === 'claro';
        var fontes = crFontesArte();
        var imagens = await Promise.all(dados.faixas.map(function (x) {
            return Promise.all(x.itens.map(function (i) { return crCarregarImagem(i.img); }));
        }));
        await fontes;
        if (vez !== crArteVez) return;

        canvas.width = f.w; canvas.height = f.h;
        var ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';
        var y0 = f.topo + f.cab, y1 = f.h - f.rod - f.base, m = 24, g = 10;
        ctx.fillStyle = claro ? '#d9e1ea' : '#101f38';
        ctx.fillRect(0, y0, f.w, y1 - y0);
        crDesenharFaixas(ctx, t, f, dados, y1);

        // No largo a lista das posições se divide em duas colunas
        var colunas = dados.lista && f.w > f.h && dados.faixas.length > 5 ? 2 : 1;
        var porColuna = Math.ceil(dados.faixas.length / colunas);
        var W = (f.w - m * 2 - g * (colunas - 1)) / colunas, H = y1 - y0 - m * 2 - g * (porColuna - 1);
        var rot = dados.lista ? Math.min(130, H / porColuna) : f.w > f.h ? 300 : 210, util = W - rot - g * 2;

        // O maior item com que todas as faixas cabem na altura
        var s = dados.lista ? Math.min(H / porColuna - g * 2, 170) : 230, linhas;
        for (; ; s -= 2) {
            var porLinha = Math.max(1, Math.floor((util + g) / (s + g)));
            linhas = dados.faixas.map(function (x) { return dados.lista ? 1 : Math.max(1, Math.ceil(x.itens.length / porLinha)); });
            var soma = linhas.reduce(function (a, l) { return a + l * (s + g) + g; }, 0);
            if (dados.lista || soma <= H || s <= 24) break;
        }
        var usado = linhas.reduce(function (a, l) { return a + l * (s + g) + g; }, 0);
        var sobra = dados.lista ? 0 : Math.max(0, H - usado) / dados.faixas.length;

        // Um corpo só para todos os nomes: o do que menos cabe
        var altura = function (n) { return (dados.lista ? H / porColuna : linhas[n] * (s + g) + g + sobra) - 12; };
        var corpo = Math.min.apply(null, dados.faixas.map(function (o, n) { return ctRotulo(ctx, o.nome, rot - 24, altura(n), 92).px; }));

        var x = m, y = y0 + m;
        dados.faixas.forEach(function (x0, n) {
            if (n && n % porColuna === 0) { x += W + g; y = y0 + m; }
            var h = altura(n) + 12;
            ctx.save();
            crCaixa(ctx, x, y, W, h, 14); ctx.clip();
            ctx.fillStyle = claro ? '#ffffff' : '#1b2d4d';
            ctx.fillRect(x, y, W, h);
            ctx.fillStyle = x0.cor;
            ctx.fillRect(x, y, rot, h);
            ctx.restore();
            var r = ctRotulo(ctx, x0.nome, rot - 24, h - 12, corpo);
            ctx.fillStyle = CR_MARINHO; ctx.textAlign = 'center';
            r.linhas.forEach(function (l, i) {
                ctx.fillText(crCortar(ctx, l, rot - 24), x + rot / 2, y + h / 2 + (i - (r.linhas.length - 1) / 2) * r.px + r.px * .34);
            });

            var cols = Math.max(1, Math.floor((util + g) / (s + g)));
            var iy = y + (h - linhas[n] * (s + g) + g) / 2;
            x0.itens.forEach(function (item, i) {
                ctDesenharItem(ctx, item, imagens[n][i], x + rot + g + (i % cols) * (s + g), iy + Math.floor(i / cols) * (s + g), s, dados.lista);
            });
            if (dados.lista && x0.itens[0]) {
                ctx.textAlign = 'left';
                ctx.fillStyle = claro ? '#0a1628' : '#ffffff';
                ctx.font = crFonte(700, Math.min(64, h * .5));
                ctx.fillText(crCortar(ctx, x0.itens[0].nome, util - s - g * 3), x + rot + s + g * 3, y + h / 2 + Math.min(64, h * .5) * .34);
            }
            y += h + g;
        });
        crTerminarArte(canvas, vez);
    }

    // Nome da faixa em até três linhas, no maior corpo que couber (até max).
    // Deixa a fonte escolhida no contexto.
    function ctRotulo(ctx, texto, w, h, max) {
        var palavras = texto.split(/\s+/), linhas;
        for (var px = max; ; px -= 2) {
            ctx.font = crFonte(800, px);
            linhas = [''];
            palavras.forEach(function (p) {
                var u = linhas.length - 1, junto = linhas[u] ? linhas[u] + ' ' + p : p;
                if (linhas[u] && ctx.measureText(junto).width > w) linhas.push(p); else linhas[u] = junto;
            });
            if (linhas.length <= 3 && linhas.length * px <= h && linhas.every(function (l) { return ctx.measureText(l).width <= w; })) break;
            if (px <= 24) break;
        }
        return { px: px, linhas: linhas.slice(0, 3) };
    }

    function ctDesenharItem(ctx, item, img, x, y, s, semNome) {
        var time = item.k[0] === 't', nomeH = time || semNome ? 0 : s * .27;
        ctx.save();
        crCaixa(ctx, x, y, s, s, s * .08); ctx.clip();
        ctx.fillStyle = '#eef2f6';
        ctx.fillRect(x, y, s, s);
        if (img && time) {
            var lado = s * .84, k = Math.min(lado / img.naturalWidth, lado / img.naturalHeight);
            ctx.drawImage(img, x + (s - img.naturalWidth * k) / 2, y + (s - img.naturalHeight * k) / 2, img.naturalWidth * k, img.naturalHeight * k);
        } else if (img) crCobrir(ctx, img, x, y, s, s - nomeH);
        else {
            ctx.fillStyle = '#5b6b80'; ctx.textAlign = 'center'; ctx.font = crFonte(800, s * .36);
            ctx.fillText(ctSigla(item.nome).toUpperCase(), x + s / 2, y + (s - nomeH) / 2 + s * .13);
        }
        if (nomeH) {
            ctx.fillStyle = CR_MARINHO;
            ctx.fillRect(x, y + s - nomeH, s, nomeH);
            ctx.fillStyle = '#ffffff'; ctx.textAlign = 'center';
            // Nome curto sai maior; o comprido encolhe até um limite, e aí é cortado
            for (var px = s * .22; px > s * .16; px -= 1) { ctx.font = crFonte(700, px); if (ctx.measureText(item.nome).width <= s * .94) break; }
            ctx.fillText(crCortar(ctx, item.nome, s * .94), x + s / 2, y + s - nomeH * .28);
        }
        ctx.restore();
    }

    document.addEventListener('DOMContentLoaded', function () {
        if (!ctEl('ctPalco')) return;
        var fonte = ctRestaurar(), sel = ctEl('ctFonte');
        if (!Array.prototype.some.call(sel.options, function (o) { return o.value === fonte; })) fonte = 'times';
        if (ctCegas) ctEl('ctTotal').value = ctCegas.postos.length <= 5 ? '5' : '10';
        ctLigar();
        // O combo com busca copia o texto do select quando ele muda
        sel.value = fonte;
        sel.removeAttribute('onchange');
        sel.dispatchEvent(new Event('change', { bubbles: true }));
        sel.addEventListener('change', function () { ctTrocarFonte(sel.value); });
        ctTrocarFonte(fonte, true);
    });
