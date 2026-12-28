/* Montagem do campo de /creators/escalacao: guardar no navegador, desfazer,
   link da montagem, campo em pé e imagem para as redes.

   O campo em si é de matchup.js (comum ao Pré-jogo); aqui se lê e se reescreve o
   que está nele. A montagem é sempre descrita com o campo DEITADO, em % do
   gramado, mesmo quando a tela o mostra em pé:

     { v, times: [casa, fora], base,          base = de que jogos veio a escalação
       campo:  [[[id, x, y], …], [ … ]],       um por time
       extras: [[{id, numero, nome, sigla, foto}], [ … ]],   avulsos e buscados
       setas:  [[time, ordem no campo, x, y]],
       formas: [{t, p: [x1,y1,x2,y2] ou pontos, texto, tx, ty}],
       cores:  [casa, fora] }

   Nada vai para o servidor: a montagem fica no localStorage e, no link, depois
   do # (que o navegador não envia). O link pode ter vindo de qualquer pessoa,
   por isso tudo passa por ccValidar antes de virar HTML.

   Precisa de creators-arte.js e matchup.js antes. */

    const CC_MAX_GUARDADAS = 30;  // montagens no navegador; a mais antiga sai
    const CC_MAX_DESFAZER = 60;

    let ccDados = null;      // o JSON do servidor para o confronto aberto
    let ccCompeticao = '';
    let ccOriginal = '';     // montagem como veio do servidor
    let ccAtual = '';
    let ccPilha = [];        // para desfazer
    let ccRefeitas = [];     // para refazer
    let ccAplicando = false; // reescrevendo o campo: as mudanças não são do creator
    let ccDoLink = ccLerLink(location.hash); // vale só para o primeiro confronto aberto

    // Botões que esta tela acrescenta à barra do campo
    function ccBarraHtml() {
        return '<span class="cc-quebra"></span>' +
            '<button type="button" id="ccDesfazer" class="btn btn-sm" onclick="ccDesfazer()" title="Desfazer (Ctrl+Z)" disabled>Desfazer</button>' +
            '<button type="button" id="ccRefazer" class="btn btn-sm" onclick="ccRefazer()" title="Refazer (Ctrl+Y)" disabled>Refazer</button>' +
            '<button type="button" id="ccRecomecar" class="btn btn-sm" onclick="ccRecomecar()" title="Volta à última escalação dos dois times e apaga os desenhos" disabled>Recomeçar</button>' +
            '<button type="button" id="ccVertical" class="btn btn-sm mu-btn-alternar" aria-pressed="false" onclick="ccAlternarVertical()" title="Campo em pé, para Shorts, Reels e TikTok">Vertical</button>' +
            '<button type="button" class="btn btn-sm cc-fora-tx" onclick="ccCopiarLink()" title="Quem abrir o link vê esta montagem">Copiar link</button>' +
            '<button type="button" class="btn btn-sm cc-fora-tx" onclick="ccAbrirArte()" title="Imagem do campo para baixar ou postar">Gerar imagem</button>';
    }

    // ── Ler o campo ───────────────────────────────────────────────────────
    function ccNum(v) { return Math.round(v * 10) / 10; }
    function ccId(v) { return /^\d+$/.test(String(v)) ? Number(v) : String(v); }
    function ccTime(t) { return t === 1 ? ccDados.casa : ccDados.visitante; }
    function ccDeitar(p) { return muVertical ? { x: p.y, y: 100 - p.x } : p; }

    function ccDoServidor(t) {
        const mapa = new Map();
        ccTime(t).elenco.concat(ccTime(t).escalacao).forEach(j => mapa.set(String(j.id), j));
        return mapa;
    }

    function ccBase() {
        return [ccDados.casa, ccDados.visitante].map(t => (t.adversario || '') + ' ' + (t.data || '')).join('|');
    }

    function ccLer() {
        const m = { v: 1, times: [ccDados.casa.id, ccDados.visitante.id], base: ccBase(),
                    campo: [], extras: [], setas: [], formas: [], cores: [] };
        [1, 2].forEach(t => {
            const doServidor = ccDoServidor(t), slots = muSlotsDoTime(t);
            m.campo.push(slots.map((s, i) => {
                (muSetas[s.id] || []).forEach(a => {
                    const p = ccDeitar(a);
                    m.setas.push([t, i, ccNum(p.x), ccNum(p.y)]);
                });
                const p = ccDeitar({ x: parseFloat(s.style.left), y: parseFloat(s.style.top) });
                return [ccId(s.dataset.jogadorid), ccNum(p.x), ccNum(p.y)];
            }));
            m.extras.push(slots.concat(Array.from(document.querySelectorAll('#muBanco' + t + ' .mu-banco-item')))
                .filter(el => !doServidor.has(el.dataset.jogadorid))
                .map(el => ({ id: ccId(el.dataset.jogadorid), numero: el.dataset.numero || '', nome: el.dataset.nome,
                              sigla: el.dataset.sigla || '', foto: el.dataset.foto || '' }))
                .sort((a, b) => String(a.id).localeCompare(String(b.id))));
            m.cores.push((muRoot.style.getPropertyValue(t === 1 ? '--cor-camisa-casa' : '--cor-camisa-vis') || MU_COR_PADRAO[t]).trim());
        });
        m.formas = muFormas.map(f => {
            const pontos = f.tipo === 'livre' ? f.pontos : [{ x: f.x1, y: f.y1 }, { x: f.x2, y: f.y2 }];
            const n = { t: f.tipo, p: [] };
            pontos.map(ccDeitar).forEach(p => n.p.push(ccNum(p.x), ccNum(p.y)));
            if (f.texto) n.texto = f.texto;
            if (f.tx != null) { const p = ccDeitar({ x: f.tx, y: f.ty }); n.tx = ccNum(p.x); n.ty = ccNum(p.y); }
            return n;
        });
        return m;
    }

    // Como o campo é mostrado: guardado junto, mas fora do desfazer
    function ccLerVista() {
        return {
            vertical: muVertical,
            so: muRoot.classList.contains('mu-so-1') ? 1 : muRoot.classList.contains('mu-so-2') ? 2 : 0,
            semPosicoes: muRoot.classList.contains('mu-sem-posicoes'),
            numeros: muRoot.classList.contains('mu-sem-fotos'),
        };
    }

    // ── Conferir o que vem de fora (link ou navegador) ────────────────────
    function ccValidar(m) {
        if (!m || m.v !== 1 || !Array.isArray(m.times) || !Array.isArray(m.campo)) return null;
        const pct = v => typeof v === 'number' && isFinite(v) ? Math.min(100, Math.max(0, v)) : null;
        const lista = (v, max) => Array.isArray(v) ? v.slice(0, max) : [];
        const texto = (v, max) => typeof v === 'string' ? v.slice(0, max) : '';
        const idOk = v => /^(fic-)?\d{1,9}$/.test(String(v));

        const n = { v: 1, times: m.times.slice(0, 2).map(Number), base: texto(m.base, 200),
                    campo: [], extras: [], setas: [], formas: [], cores: [] };
        [0, 1].forEach(i => {
            const vistos = new Set();
            n.campo.push(lista(m.campo[i], MU_MAX_TITULARES)
                .filter(j => Array.isArray(j) && idOk(j[0]) && pct(j[1]) != null && pct(j[2]) != null)
                .map(j => [ccId(j[0]), pct(j[1]), pct(j[2])]));
            n.extras.push(lista((m.extras || [])[i], 40)
                .filter(j => j && idOk(j.id) && texto(j.nome, 60) && !vistos.has(String(j.id)) && vistos.add(String(j.id)))
                .map(j => ({ id: ccId(j.id), numero: texto(j.numero, 3), nome: texto(j.nome, 60), sigla: texto(j.sigla, 12),
                             // Só foto do próprio site: um link não pode apontar para outro lugar
                             foto: /^\/MediaProxy\/[\w/]+\?url=/.test(j.foto || '') ? texto(j.foto, 500) : '' })));
            const cor = (m.cores || [])[i];
            n.cores.push(/^#[0-9a-f]{6}$/i.test(cor) ? cor : MU_COR_PADRAO[i + 1]);
        });
        n.setas = lista(m.setas, 120).filter(s => Array.isArray(s) && (s[0] === 1 || s[0] === 2) &&
            Number.isInteger(s[1]) && s[1] >= 0 && s[1] < MU_MAX_TITULARES && pct(s[2]) != null && pct(s[3]) != null)
            .map(s => [s[0], s[1], pct(s[2]), pct(s[3])]);
        n.formas = lista(m.formas, 60).map(f => {
            const p = lista(f && f.p, 1200).map(pct);
            if (!f || ['rect', 'elipse', 'livre'].indexOf(f.t) < 0 || p.length < 4 || p.length % 2 || p.includes(null)) return null;
            const o = { t: f.t, p: f.t === 'livre' ? p : p.slice(0, 4) };
            if (texto(f.texto, 80)) o.texto = texto(f.texto, 80);
            if (pct(f.tx) != null && pct(f.ty) != null) { o.tx = pct(f.tx); o.ty = pct(f.ty); }
            return o;
        }).filter(Boolean);
        return n;
    }

    // ── Reescrever o campo ────────────────────────────────────────────────
    // Devolve quantos jogadores ficaram de fora (saíram do time desde então).
    function ccAplicar(m) {
        const emPe = muVertical;
        let perdidos = 0;
        ccAplicando = true;
        try {
            muGirar(false);
            document.querySelector('.mu-forma-input')?.remove();
            muLimparOrigemSeta();
            muSetas = {};
            const campo = document.getElementById('muCampo');
            campo.querySelectorAll('.mu-slot').forEach(s => s.remove());

            [1, 2].forEach(t => {
                const jogadores = ccDoServidor(t), emCampo = new Set();
                m.extras[t - 1].forEach(j => {
                    jogadores.set(String(j.id), j);
                    // Avulso criado depois não pode repetir o id de um restaurado
                    if (String(j.id).startsWith('fic-')) muFicSeq = Math.max(muFicSeq, parseInt(String(j.id).slice(4), 10));
                });
                let html = '';
                m.campo[t - 1].forEach((c, i) => {
                    const j = jogadores.get(String(c[0]));
                    if (!j || emCampo.has(String(c[0]))) { perdidos++; return; }
                    emCampo.add(String(c[0]));
                    html += muSlotHtml(t, i, { ...j, x: c[1], y: c[2] });
                });
                campo.insertAdjacentHTML('beforeend', html);

                const fora = j => !emCampo.has(String(j.id));
                document.getElementById('muBanco' + t).innerHTML =
                    m.extras[t - 1].concat(ccTime(t).escalacao, ccTime(t).elenco).filter(fora)
                        .filter((j, i, l) => l.findIndex(o => String(o.id) === String(j.id)) === i)
                        .map(j => muBancoItemHtml(t, j)).join('');

                muSetCorTime(t, m.cores[t - 1]);
                const cor = document.querySelector('#muBancoBox' + t + ' .mu-banco-cor');
                if (cor) cor.value = m.cores[t - 1];
            });

            m.setas.forEach(s => {
                const id = 'mu-slot-' + s[0] + '-' + s[1];
                if (document.getElementById(id)) (muSetas[id] = muSetas[id] || []).push({ x: s[2], y: s[3] });
            });
            muFormas = m.formas.map(f => {
                const pontos = [];
                for (let i = 0; i < f.p.length; i += 2) pontos.push({ x: f.p[i], y: f.p[i + 1] });
                const fim = pontos[pontos.length - 1];
                return { tipo: f.t, x1: pontos[0].x, y1: pontos[0].y, x2: fim.x, y2: fim.y, pontos: pontos,
                         texto: f.texto, tx: f.tx, ty: f.ty };
            });
            muGirar(emPe);
            muAjustarSlots3d();
            muDesenharSetas();
            muDesenharFormas();
        } finally { ccAplicando = false; }
        return perdidos;
    }

    function ccAplicarVista(v) {
        if (!v) return;
        ccAplicando = true;
        try {
            muGirar(!!v.vertical);
            if (v.so === 1 || v.so === 2) muMostrarTime(v.so);
            if (v.semPosicoes) muTogglePosicoes();
            if (v.numeros) muTrocarVisual('numero');
        } finally { ccAplicando = false; }
    }

    // ── Abrir o confronto ─────────────────────────────────────────────────
    function ccIniciar(dados, competicao) {
        if (!dados.casa || !dados.visitante) return; // um dos times sem escalação: não há campo
        ccDados = dados;
        ccCompeticao = competicao || '';
        ccPilha = [];
        ccRefeitas = [];
        ccOriginal = ccAtual = JSON.stringify(ccLer());

        const guardada = ccBuscarGuardada();
        if (guardada) {
            const perdidos = ccAplicar(guardada.montagem);
            ccAplicarVista(guardada.vista);
            ccAtual = JSON.stringify(ccLer());
            if (ccAtual !== ccOriginal) {
                muAviso(guardada.montagem.base !== ccBase()
                    ? 'Montagem sua, de antes do último jogo. Recomeçar traz a escalação nova.'
                    : perdidos ? 'Sua montagem voltou, sem quem saiu do time.'
                        : 'Sua última montagem voltou.');
            }
        }

        const link = ccDoLink;
        ccDoLink = null;
        if (link && link.montagem.times[0] === dados.casa.id && link.montagem.times[1] === dados.visitante.id) {
            ccAplicar(link.montagem);
            if (!guardada) ccAplicarVista(link.vista);
            ccMudou(); // entra como uma mudança: Desfazer devolve o que havia antes
            muAviso('Montagem do link aberta.');
        }
        ccBotoes();
    }

    // Chamado por matchup.js depois de cada mudança
    function ccMudou() {
        if (ccAplicando || !ccDados) return;
        const novo = JSON.stringify(ccLer());
        if (novo !== ccAtual) {
            ccPilha.push(ccAtual);
            if (ccPilha.length > CC_MAX_DESFAZER) ccPilha.shift();
            ccRefeitas = [];
            ccAtual = novo;
        }
        ccGuardar();
        ccBotoes();
    }

    function ccIrPara(estado) {
        ccAplicar(JSON.parse(estado));
        ccAtual = estado;
        ccGuardar();
        ccBotoes();
    }
    function ccDesfazer() {
        if (!ccPilha.length) return;
        ccRefeitas.push(ccAtual);
        ccIrPara(ccPilha.pop());
    }
    function ccRefazer() {
        if (!ccRefeitas.length) return;
        ccPilha.push(ccAtual);
        ccIrPara(ccRefeitas.pop());
    }
    function ccRecomecar() {
        ccAplicar(JSON.parse(ccOriginal));
        ccMudou();
        muAviso('Voltou à última escalação. Desfazer traz a sua montagem de volta.');
    }

    function ccAlternarVertical() {
        muGirar(!muVertical);
        ccMudou();
    }

    function ccBotoes() {
        const liga = (id, sim) => { const b = document.getElementById(id); if (b) b.disabled = !sim; };
        liga('ccDesfazer', ccPilha.length);
        liga('ccRefazer', ccRefeitas.length);
        liga('ccRecomecar', ccAtual !== ccOriginal);
        const v = document.getElementById('ccVertical');
        if (v) { v.classList.toggle('ativo', muVertical); v.setAttribute('aria-pressed', String(muVertical)); }
    }

    document.addEventListener('keydown', ev => {
        if (!(ev.ctrlKey || ev.metaKey) || ev.altKey || !ccDados || !document.getElementById('muCampo')) return;
        if (ev.target.closest && ev.target.closest('input, textarea, select, dialog')) return;
        const tecla = ev.key.toLowerCase();
        if (tecla === 'z' && !ev.shiftKey) { ev.preventDefault(); ccDesfazer(); }
        else if (tecla === 'y' || (tecla === 'z' && ev.shiftKey)) { ev.preventDefault(); ccRefazer(); }
    });

    // ── Guardar no navegador ──────────────────────────────────────────────
    function ccChave() { return 'crCampo:' + ccDados.casa.id + ':' + ccDados.visitante.id; }

    function ccBuscarGuardada() {
        try {
            const g = JSON.parse(localStorage.getItem(ccChave()) || 'null');
            const m = g && ccValidar(g.montagem);
            return m ? { montagem: m, vista: g.vista } : null;
        } catch (e) { return null; }
    }

    function ccGuardar() {
        const chave = ccChave(), vista = ccLerVista();
        const intacta = ccAtual === ccOriginal && !vista.vertical && !vista.so && !vista.semPosicoes && !vista.numeros;
        try {
            let ordem = JSON.parse(localStorage.getItem('crCampo:ordem') || '[]');
            ordem = (Array.isArray(ordem) ? ordem : []).filter(c => c !== chave);
            if (intacta) localStorage.removeItem(chave);
            else {
                localStorage.setItem(chave, JSON.stringify({ montagem: JSON.parse(ccAtual), vista: vista }));
                ordem.push(chave);
            }
            ordem.splice(0, Math.max(0, ordem.length - CC_MAX_GUARDADAS)).forEach(c => localStorage.removeItem(c));
            localStorage.setItem('crCampo:ordem', JSON.stringify(ordem));
        } catch (e) { /* aba privada ou navegador cheio: a tela segue sem guardar */ }
    }

    // ── Link da montagem ──────────────────────────────────────────────────
    function ccLerLink(hash) {
        if (!hash || hash.indexOf('#m=') !== 0) return null;
        try {
            const bin = atob(hash.slice(3).replace(/-/g, '+').replace(/_/g, '/'));
            const j = JSON.parse(new TextDecoder().decode(Uint8Array.from(bin, c => c.charCodeAt(0))));
            const m = ccValidar(j.montagem);
            return m ? { montagem: m, vista: j.vista } : null;
        } catch (e) { return null; }
    }

    async function ccCopiarLink() {
        const bytes = new TextEncoder().encode(JSON.stringify({ montagem: JSON.parse(ccAtual), vista: ccLerVista() }));
        let bin = '';
        bytes.forEach(b => { bin += String.fromCharCode(b); });
        const hash = '#m=' + btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
        try {
            await navigator.clipboard.writeText(location.origin + location.pathname + location.search + hash);
            muAviso('Link copiado. Quem abrir vê esta montagem.');
        } catch (e) {
            history.replaceState(null, '', location.pathname + location.search + hash);
            muAviso('O link está na barra de endereço. Copie de lá.');
        }
    }

    // Colar um link de montagem com a tela já aberta só troca o que vem depois do #
    window.addEventListener('hashchange', () => { if (location.hash.indexOf('#m=') === 0) location.reload(); });

    // ── Imagem ────────────────────────────────────────────────────────────
    function ccTituloPadrao() {
        const so = ccLerVista().so;
        return so ? ccTime(so).nome : ccDados.casa.nome + ' x ' + ccDados.visitante.nome;
    }

    function ccAbrirArte() {
        document.getElementById('crArteTitulo').defaultValue = ccTituloPadrao();
        crMostrarArte(ccTituloPadrao(), '');
    }

    function crNomeArquivo() { return crArquivo(['escalacao', ccTituloPadrao()]); }

    function crAtualizarArte() {
        const prefs = crGuardarPrefs(), vista = ccLerVista(), m = ccLer();
        const titulo = document.getElementById('crArteTitulo').value.trim() || ccTituloPadrao();
        const times = vista.so ? [vista.so] : [1, 2];
        const jogadores = [];
        times.forEach(t => muSlotsDoTime(t).forEach((s, i) => {
            const c = m.campo[t - 1][i];
            jogadores.push({ time: t, ordem: i, x: c[1], y: c[2], nome: s.dataset.nome, numero: s.dataset.numero,
                             sigla: vista.semPosicoes ? '' : s.dataset.sigla, foto: vista.numeros ? '' : s.dataset.foto });
        }));
        const canvas = document.getElementById('crArteCanvas');
        canvas.setAttribute('aria-label', titulo + ': ' + jogadores.map(j => j.nome).join(', '));
        ccDesenharArte(canvas, {
            titulo: titulo, subtitulo: ccCompeticao || 'Escalações', assinatura: prefs.assinatura,
            tema: prefs.tema, formato: prefs.formato, so: vista.so, cores: m.cores,
            escudosUrl: times.map(t => ccTime(t).escudo), jogadores: jogadores,
            setas: m.setas.filter(s => times.includes(s[0])), formas: m.formas,
        }).catch(() => crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.'));
    }

    // % do gramado deitado → px na imagem. Em pé, o time da esquerda fica em
    // cima. Com um time só e nada além do meio, só a metade dele aparece, e em
    // pé ele ataca para cima.
    function ccMapa(dados, q) {
        const emPe = dados.formato !== 'largo';
        const px = (u, v) => ({ x: q.x + u * q.w, y: q.y + v * q.h });
        if (!dados.so) return (x, y) => emPe ? px(1 - y / 100, x / 100) : px(x / 100, y / 100);

        const daEsq = dados.so === 1;
        const xs = dados.jogadores.map(j => j.x).concat(dados.setas.map(s => s[2]));
        dados.formas.forEach(f => f.p.forEach((v, i) => { if (i % 2 === 0) xs.push(v); }));
        const longe = Math.max(0, ...xs.map(x => daEsq ? x : 100 - x));
        const alcance = longe <= 52 ? 56 : 100;
        return (x, y) => {
            const a = (daEsq ? x : 100 - x) / alcance;
            return emPe ? px(daEsq ? y / 100 : 1 - y / 100, 1 - a) : px(daEsq ? a : 1 - a, y / 100);
        };
    }

    async function ccDesenharArte(canvas, dados) {
        const vez = crComecarArte();
        const f = CR_FORMATOS[dados.formato], t = CR_TEMAS[dados.tema];
        const imagens = await Promise.all([
            Promise.all(dados.jogadores.map(j => crCarregarImagem(j.foto))),
            Promise.all(dados.escudosUrl.map(crCarregarImagem)),
            crFontesArte(),
        ]);
        if (vez !== crArteVez) return;
        dados.escudos = imagens[1];

        canvas.width = f.w; canvas.height = f.h;
        const ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';

        const y0 = f.topo + f.cab, y1 = f.h - f.rod - f.base, m = 24;
        const q = { x: m, y: y0 + m, w: f.w - 2 * m, h: y1 - y0 - 2 * m };
        const mapa = ccMapa(dados, q);
        ccDesenharGramado(ctx, t, f.w, y0, y1, dados.formato !== 'largo', mapa);

        ctx.save();
        ctx.beginPath(); ctx.rect(0, y0, f.w, y1 - y0); ctx.clip();
        const disposto = ccDispor(dados.jogadores, mapa, q), d = disposto.d;
        const lugar = j => disposto.lugares[dados.jogadores.indexOf(j)];
        ccDesenharFormas(ctx, dados.formas, mapa);
        dados.setas.forEach(s => {
            const j = dados.jogadores.find(o => o.time === s[0] && o.ordem === s[1]);
            if (j) ccDesenharSeta(ctx, lugar(j), mapa(s[2], s[3]), d / 2);
        });
        dados.jogadores.forEach((j, i) => ccDesenharJogador(ctx, j, imagens[0][i], lugar(j), d, dados.cores[j.time - 1]));
        ctx.restore();

        crDesenharFaixas(ctx, t, f, dados, y1);
        crTerminarArte(canvas, vez);
    }

    function ccDesenharGramado(ctx, t, W, y0, y1, emPe, mapa) {
        const n = 12, H = y1 - y0;
        for (let i = 0; i < n; i++) {
            ctx.fillStyle = i % 2 ? t.b : t.a;
            if (emPe) ctx.fillRect(0, Math.floor(y0 + H * i / n), W, Math.ceil(H / n) + 1);
            else ctx.fillRect(Math.floor(W * i / n), y0, Math.ceil(W / n) + 1, H);
        }
        ctx.save();
        ctx.beginPath(); ctx.rect(0, y0, W, H); ctx.clip();
        ctx.strokeStyle = t.linha; ctx.lineWidth = 4;
        const linha = pontos => {
            ctx.beginPath();
            pontos.forEach((p, i) => { const c = mapa(p[0], p[1]); if (i) ctx.lineTo(c.x, c.y); else ctx.moveTo(c.x, c.y); });
            ctx.stroke();
        };
        const caixa = (xa, ya, xb, yb) => linha([[xa, ya], [xb, ya], [xb, yb], [xa, yb], [xa, ya]]);
        // Medidas de um campo de 105 × 68 m
        caixa(0, 0, 100, 100);
        linha([[50, 0], [50, 100]]);
        // Redondo mesmo quando o formato estica o campo: raio pela média dos lados
        const c = mapa(50, 50), px = mapa(58.7, 50), py = mapa(50, 63.5);
        ctx.beginPath();
        ctx.arc(c.x, c.y, Math.sqrt(Math.hypot(px.x - c.x, px.y - c.y) * Math.hypot(py.x - c.x, py.y - c.y)), 0, Math.PI * 2);
        ctx.stroke();
        [[0, 1], [100, -1]].forEach(l => {
            caixa(l[0], 20.4, l[0] + l[1] * 15.7, 79.6);
            caixa(l[0], 36.5, l[0] + l[1] * 5.2, 63.5);
        });
        ctx.restore();
    }

    // Espaço de um jogador (círculo d, sigla em cima, nome embaixo), em círculos
    const CC_LARG = 1.7, CC_ACIMA = .74, CC_ABAIXO = .88;

    function ccDentro(p, d, q) {
        return { x: Math.min(Math.max(p.x, q.x + d * CC_LARG / 2), q.x + q.w - d * CC_LARG / 2),
                 y: Math.min(Math.max(p.y, q.y + d * CC_ACIMA), q.y + q.h - d * CC_ABAIXO) };
    }

    // O maior círculo em que ninguém cobre ninguém. Quem está perto demais (o
    // goleiro e o zagueiro, quase sempre) é afastado um pouco, até 0,8 círculo:
    // sem isso uma dupla colada encolheria os 22.
    function ccDispor(jogadores, mapa, q) {
        const natural = jogadores.map(j => mapa(j.x, j.y));
        for (let d = 136; ; d -= 4) {
            const lx = d * CC_LARG, ly = d * (CC_ACIMA + CC_ABAIXO), limite = d * .8;
            let c = natural.map(p => ccDentro(p, d, q)), livre = false;
            for (let volta = 0; volta < 80 && !livre; volta++) {
                livre = true;
                for (let i = 0; i < c.length; i++) for (let k = i + 1; k < c.length; k++) {
                    const dx = c[k].x - c[i].x, dy = c[k].y - c[i].y;
                    const px = lx - Math.abs(dx), py = ly - Math.abs(dy);
                    if (px <= 1 || py <= 1) continue;
                    livre = false;
                    // Pelo lado em que falta menos
                    if (px < py) { const m = (px / 2 + .5) * (dx < 0 ? -1 : 1); c[i].x -= m; c[k].x += m; }
                    else { const m = (py / 2 + .5) * (dy < 0 ? -1 : 1); c[i].y -= m; c[k].y += m; }
                }
                c = c.map(p => ccDentro(p, d, q));
            }
            const perto = c.every((p, i) => {
                const o = ccDentro(natural[i], d, q);
                return Math.hypot(p.x - o.x, p.y - o.y) <= limite;
            });
            if ((livre && perto) || d <= 60) return { d: d, lugares: c };
        }
    }

    function ccDesenharJogador(ctx, j, foto, p, d, cor) {
        const r = d / 2;
        ctx.save();
        ctx.shadowColor = 'rgba(0,0,0,.45)'; ctx.shadowBlur = d * .12; ctx.shadowOffsetY = d * .04;
        ctx.fillStyle = foto ? '#e6ebf1' : cor;
        ctx.beginPath(); ctx.arc(p.x, p.y, r, 0, Math.PI * 2); ctx.fill();
        ctx.restore();
        if (foto) {
            ctx.save();
            ctx.beginPath(); ctx.arc(p.x, p.y, r, 0, Math.PI * 2); ctx.clip();
            crCobrir(ctx, foto, p.x - r, p.y - r, d, d);
            ctx.restore();
        }
        ctx.strokeStyle = foto ? cor : '#ffffff'; ctx.lineWidth = Math.max(4, d * .06);
        ctx.beginPath(); ctx.arc(p.x, p.y, r, 0, Math.PI * 2); ctx.stroke();

        ctx.textAlign = 'center';
        if (!foto) {
            ctx.fillStyle = ccCorDoTexto(cor); ctx.font = crFonte(800, d * .5);
            ctx.fillText(j.numero || (j.sigla === '?' ? '' : j.sigla), p.x, p.y + d * .17);
        } else if (j.numero) {
            const s = d * .17;
            ctx.fillStyle = '#0a1628';
            ctx.beginPath(); ctx.arc(p.x - r * .82, p.y - r * .62, s, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = '#ffffff'; ctx.font = crFonte(800, s * 1.25);
            ctx.fillText(j.numero, p.x - r * .82, p.y - r * .62 + s * .43);
        }
        if (j.sigla && j.sigla !== '?') {
            ctx.font = crFonte(800, d * .2);
            ctx.lineWidth = d * .06; ctx.lineJoin = 'round'; ctx.strokeStyle = 'rgba(6,14,28,.85)';
            ctx.strokeText(j.sigla, p.x, p.y - r - d * .07);
            ctx.fillStyle = '#f5c842';
            ctx.fillText(j.sigla, p.x, p.y - r - d * .07);
        }

        ctx.font = crFonte(700, d * .25);
        const nome = crCortar(ctx, j.nome, d * (CC_LARG - .14));
        const w = ctx.measureText(nome).width + d * .14, h = d * .31, y = p.y + r + d * .045;
        ctx.fillStyle = 'rgba(6,14,28,.9)';
        crCaixa(ctx, p.x - w / 2, y, w, h, d * .05); ctx.fill();
        ctx.fillStyle = cor;
        ctx.fillRect(p.x - w / 2 + d * .04, y + h - d * .035, w - d * .08, d * .035);
        ctx.fillStyle = '#ffffff';
        ctx.fillText(nome, p.x, y + d * .22);
    }

    // Preto ou branco, o que se ler melhor sobre a cor do time
    function ccCorDoTexto(hex) {
        const c = [1, 3, 5].map(i => parseInt(hex.substr(i, 2), 16));
        return c[0] * .299 + c[1] * .587 + c[2] * .114 > 150 ? '#0a1628' : '#ffffff';
    }

    function ccDesenharSeta(ctx, a, b, raio) {
        const dist = Math.hypot(b.x - a.x, b.y - a.y);
        if (dist < raio + 20) return;
        const ux = (b.x - a.x) / dist, uy = (b.y - a.y) / dist, c = 26;
        ctx.save();
        ctx.strokeStyle = ctx.fillStyle = '#facc15'; ctx.lineWidth = 7; ctx.lineCap = 'round';
        ctx.shadowColor = 'rgba(0,0,0,.5)'; ctx.shadowBlur = 5; ctx.shadowOffsetY = 2;
        ctx.beginPath();
        ctx.moveTo(a.x + ux * raio, a.y + uy * raio);
        ctx.lineTo(b.x - ux * c * .8, b.y - uy * c * .8);
        ctx.stroke();
        ctx.beginPath();
        ctx.moveTo(b.x, b.y);
        ctx.lineTo(b.x - ux * c - uy * c * .55, b.y - uy * c + ux * c * .55);
        ctx.lineTo(b.x - ux * c + uy * c * .55, b.y - uy * c - ux * c * .55);
        ctx.closePath(); ctx.fill();
        ctx.restore();
    }

    function ccDesenharFormas(ctx, formas, mapa) {
        formas.forEach(f => {
            const p = [];
            for (let i = 0; i < f.p.length; i += 2) p.push(mapa(f.p[i], f.p[i + 1]));
            const xs = p.map(o => o.x), ys = p.map(o => o.y);
            const x = Math.min(...xs), y = Math.min(...ys), w = Math.max(...xs) - x, h = Math.max(...ys) - y;
            ctx.save();
            ctx.strokeStyle = '#ef4444'; ctx.fillStyle = 'rgba(239,68,68,.12)';
            ctx.lineWidth = 6; ctx.lineJoin = ctx.lineCap = 'round';
            if (f.t === 'livre') {
                ctx.beginPath();
                p.forEach((o, i) => { if (i) ctx.lineTo(o.x, o.y); else ctx.moveTo(o.x, o.y); });
            } else if (f.t === 'elipse') {
                ctx.beginPath(); ctx.ellipse(x + w / 2, y + h / 2, w / 2, h / 2, 0, 0, Math.PI * 2); ctx.fill();
            } else {
                crCaixa(ctx, x, y, w, h, Math.min(14, w / 2, h / 2)); ctx.fill();
            }
            ctx.stroke();
            if (f.texto) {
                const c = f.tx != null ? mapa(f.tx, f.ty) : { x: x + w / 2, y: y + h / 2 };
                ctx.font = crFonte(800, 38); ctx.textAlign = 'center';
                ctx.lineWidth = 9; ctx.strokeStyle = 'rgba(6,14,28,.85)';
                ctx.strokeText(f.texto, c.x, c.y + 13);
                ctx.fillStyle = '#ffffff';
                ctx.fillText(f.texto, c.x, c.y + 13);
            }
            ctx.restore();
        });
    }
