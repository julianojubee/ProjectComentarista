// Editor de lance (/EditorLance): tela.
//
// O modelo é o do comentário tático de TV: o lance roda, CONGELA, a marcação
// aparece, some e o lance segue. Por isso toda marcação pertence a um
// congelamento, e nenhuma precisa acompanhar jogador em movimento.
//
// Desenho em editor-lance-desenho.js; geração do MP4 em editor-lance-exportar.js.
(function () {
    'use strict';

    var el = function (id) { return document.getElementById('el-' + id); };
    var video = el('video'), canvas = el('canvas'), palco = el('palco');
    var ctx = canvas.getContext('2d');
    var D = window.LanceDesenho, X = window.LanceExportar;

    var MAX_SAIDA = 180;      // o MP4 é montado na memória do navegador
    var CORES = [['#ffffff', 'Branco'], ['#ffd400', 'Amarelo'], ['#ff4b3e', 'Vermelho'], ['#37b6ff', 'Azul'], ['#42e07a', 'Verde']];
    var NOMES = { coluna: 'Coluna de luz', anel: 'Anel no pé', nome: 'Nome', seta: 'Seta', linha: 'Linha', elipse: 'Elipse', area: 'Área' };
    var DICAS = {
        mover: 'Clique numa marcação para arrastar ou ajustar. Desenhar congela o quadro atual sozinho.',
        coluna: 'Clique no pé do jogador.',
        anel: 'Clique no pé do jogador.',
        nome: 'Clique onde o nome deve ficar.',
        seta: 'Arraste do começo até a ponta.',
        linha: 'Arraste de um lado ao outro.',
        elipse: 'Arraste no comprimento da elipse; a largura se ajusta depois.',
        area: 'Clique em cada canto. Enter ou duplo clique termina, Esc desiste.'
    };
    var FORMATOS = {
        h: { largura: 1920, altura: 1080, modo: 'inteiro', sufixo: 'horizontal' },
        v: { largura: 1080, altura: 1920, modo: 'preencher', sufixo: 'vertical' },
        vi: { largura: 1080, altura: 1920, modo: 'inteiro', sufixo: 'vertical' }
    };

    // ── Estado ───────────────────────────────────────────────────────────

    var arquivo = null, urlArquivo = null, carregado = false;
    var fps = 30;
    var est = { inicio: 0, fim: 0, paradas: [] };
    var historico = [], alterado = false;
    var ferramenta = 'mover';
    var selecionada = null;       // índice da marcação no congelamento ativo
    var paradaVista = null;       // congelamento que o painel mostra
    var rascunho = null;          // marcação sendo criada
    var arrasto = null;
    var previa = null;
    var corAtual = '#ffffff';

    function guardar() {
        historico.push(JSON.stringify(est));
        if (historico.length > 100) historico.shift();
        alterado = true;
        el('desfazer').disabled = false;
    }

    function desfazer() {
        if (!historico.length) return;
        est = JSON.parse(historico.pop());
        selecionada = null; rascunho = null; arrasto = null;
        el('desfazer').disabled = !historico.length;
        pintarPainel();
    }

    // ── Tempo ────────────────────────────────────────────────────────────

    // Começo e meio do quadro que contém t. Congelar no meio evita que
    // arredondamento mostre um quadro na tela e outro no arquivo.
    function comeco(t) { return Math.floor(t * fps + 0.001) / fps; }
    function meio(t) { return Math.min(comeco(t) + 0.5 / fps, video.duration || Infinity); }

    function fmt(s) {
        s = Math.max(0, s || 0);
        var c = Math.floor(s * 100 + 0.0001), m = Math.floor(c / 6000);
        return m + ':' + ('0' + Math.floor(c % 6000 / 100)).slice(-2) + ',' + ('0' + c % 100).slice(-2);
    }

    function ir(t) {
        pararPrevia();
        video.pause();
        video.currentTime = meio(Math.max(0, Math.min(t, video.duration - 0.5 / fps)));
    }

    function paradaAtiva() {
        if (!carregado || !video.paused) return null;
        var t = video.currentTime;
        return est.paradas.find(function (p) { return Math.abs(p.t - t) < 0.4 / fps; }) || null;
    }

    function garantirParada() {
        var p = paradaAtiva();
        if (p) return p;
        video.pause();
        var t = meio(video.currentTime);
        // Reposiciona sempre: ao pausar, a imagem pode estar um quadro atrás do relógio.
        video.currentTime = t;
        p = est.paradas.find(function (q) { return Math.abs(q.t - t) < 0.4 / fps; });
        if (p) return p;
        p = { t: t, dur: 4, marcas: [] };
        est.paradas.push(p);
        est.paradas.sort(function (a, b) { return a.t - b.t; });
        return p;
    }

    function dentro(p) { return p.t >= est.inicio && p.t < est.fim; }

    function paradasParaExportar() {
        return est.paradas.map(function (p) {
            return { t: p.t, corte: comeco(p.t), dur: p.dur, marcas: p.marcas };
        });
    }

    function duracaoFinal() { return X.montarTrechos(est.inicio, est.fim, paradasParaExportar()).total; }

    // ── Arquivo ──────────────────────────────────────────────────────────

    function abrir(f) {
        if (!f) return;
        if (alterado && !confirm('Abrir outro vídeo descarta os desenhos deste. Continuar?')) return;
        pararPrevia();
        carregado = false;
        ativar(false);
        arquivo = f;
        fps = 30;
        est = { inicio: 0, fim: 0, paradas: [] };
        historico = []; alterado = false; selecionada = null; rascunho = null; arrasto = null;
        el('desfazer').disabled = true;
        if (urlArquivo) URL.revokeObjectURL(urlArquivo);
        urlArquivo = URL.createObjectURL(f);
        video.src = urlArquivo;
        el('paradas').textContent = '';
        el('barra-clipe').querySelector('.el-marcos').textContent = '';
        el('trecho-txt').textContent = '';
        el('vazio').hidden = true;
        el('arquivo-nome').textContent = f.name;
    }

    function ativar(sim) {
        ['controles', 'barras', 'painel'].forEach(function (id) { el(id).inert = !sim; });
    }

    video.addEventListener('loadedmetadata', async function () {
        var este = arquivo;
        if (!video.videoWidth || !isFinite(video.duration)) {
            falhaAoAbrir('Não foi possível ler a imagem deste vídeo. Converta para MP4 (H.264) e tente de novo.');
            return;
        }
        try {
            var lido = await X.lerFps(este);
            if (este !== arquivo) return;
            if (lido >= 5 && lido <= 240) fps = lido;
        } catch (e) { if (este !== arquivo) return; /* sem a taxa, segue com 30 */ }
        est.fim = video.duration;
        el('duracao').textContent = fmt(video.duration);
        carregado = true;
        ativar(true);
        pintarPainel();
    });

    video.addEventListener('error', function () {
        if (video.getAttribute('src')) falhaAoAbrir('O navegador não abre este formato. Converta para MP4 (H.264) e tente de novo.');
    });

    function falhaAoAbrir(msg) {
        carregado = false;
        arquivo = null;
        ativar(false);
        video.removeAttribute('src');
        video.load();
        el('vazio').hidden = false;
        el('arquivo-nome').textContent = '';
        aviso(msg, true);
    }

    el('arquivo').addEventListener('change', function () { abrir(this.files[0]); this.value = ''; });
    palco.addEventListener('dragover', function (e) { e.preventDefault(); palco.classList.add('arrastando'); });
    palco.addEventListener('dragleave', function () { palco.classList.remove('arrastando'); });
    palco.addEventListener('drop', function (e) {
        e.preventDefault();
        palco.classList.remove('arrastando');
        abrir(e.dataTransfer.files[0]);
    });
    window.addEventListener('beforeunload', function (e) { if (alterado) e.preventDefault(); });

    // ── Prévia com os congelamentos ──────────────────────────────────────

    function iniciarPrevia() {
        selecionada = null; rascunho = null;
        escolher('mover');
        previa = { fila: est.paradas.filter(dentro), parada: null, desde: 0 };
        video.currentTime = est.inicio;
        video.play();
        el('previa').textContent = 'Parar';
    }

    function pararPrevia() {
        if (!previa) return;
        previa = null;
        video.pause();
        el('previa').textContent = 'Assistir resultado';
    }

    function andarPrevia(agora) {
        if (previa.parada) {
            if (agora - previa.desde >= previa.parada.dur * 1000) { previa.parada = null; video.play(); }
            return;
        }
        if (video.seeking) return;
        if (previa.fila.length && video.currentTime >= previa.fila[0].t) {
            previa.parada = previa.fila.shift();
            previa.desde = agora;
            video.pause();
            video.currentTime = previa.parada.t;
        } else if (video.currentTime >= est.fim || video.ended) {
            pararPrevia();
        }
    }

    // ── Pintura do palco ─────────────────────────────────────────────────

    function retangulo() {
        return D.enquadrar(video.videoWidth, video.videoHeight, palco.clientWidth, palco.clientHeight, 'inteiro', 0.5);
    }

    function pegadores(m, r) {
        var lista = m.p.map(function (p, i) { return { x: r.x + p[0] * r.w, y: r.y + p[1] * r.h, i: i }; });
        if (m.tipo === 'nome') return [];
        if (m.tipo === 'coluna' || m.tipo === 'anel') {
            return [{ x: lista[0].x + m.larg * r.h / 2, y: lista[0].y, larg: true }];
        }
        if (m.tipo === 'elipse') {
            var e = D.geometriaElipse(m, r);
            lista.push({ x: e.cx - Math.sin(e.ang) * e.b, y: e.cy + Math.cos(e.ang) * e.b, larg: true });
        }
        return lista;
    }

    function pintar(agora) {
        requestAnimationFrame(pintar);
        var dpr = window.devicePixelRatio || 1;
        var W = palco.clientWidth, H = palco.clientHeight;
        if (canvas.width !== Math.round(W * dpr) || canvas.height !== Math.round(H * dpr)) {
            canvas.width = Math.round(W * dpr);
            canvas.height = Math.round(H * dpr);
        }
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        ctx.clearRect(0, 0, W, H);
        if (!carregado) return;
        if (previa) andarPrevia(agora);

        var r = retangulo();
        if (previa) {
            if (previa.parada) {
                var alfa = D.alfaNaParada((agora - previa.desde) / 1000, previa.parada.dur);
                previa.parada.marcas.forEach(function (m) { D.desenharMarca(ctx, r, m, alfa); });
            }
        } else {
            var p = paradaAtiva();
            if (p !== paradaVista) {
                // Durante a criação o congelamento nasce junto com a marcação: não largar a seleção.
                if (!arrasto) selecionada = null;
                paradaVista = p;
                pintarPainel();
            }
            if (p) p.marcas.forEach(function (m) { D.desenharMarca(ctx, r, m); });
            if (rascunho) D.desenharMarca(ctx, r, rascunho);
            if (p && selecionada != null && p.marcas[selecionada]) pintarPegadores(p.marcas[selecionada], r);
        }

        if (el('formato').value === 'v') {
            var visivel = Math.min(r.w, r.h * 9 / 16), x0 = r.x + (r.w - visivel) * +el('pos').value;
            ctx.fillStyle = 'rgba(0,0,0,.6)';
            ctx.fillRect(r.x, r.y, x0 - r.x, r.h);
            ctx.fillRect(x0 + visivel, r.y, r.x + r.w - x0 - visivel, r.h);
        }
        pintarTempo();
    }

    function pintarPegadores(m, r) {
        if (m.tipo === 'nome') {
            var c = D.caixaNome(ctx, r, m);
            ctx.strokeStyle = '#ffd400';
            ctx.lineWidth = 1.5;
            ctx.strokeRect(c.x - 3, c.y - 3, c.w + 6, c.h + 6);
        }
        pegadores(m, r).forEach(function (g) {
            ctx.beginPath();
            ctx.arc(g.x, g.y, 6, 0, Math.PI * 2);
            ctx.fillStyle = g.larg ? '#ffd400' : '#fff';
            ctx.fill();
            ctx.lineWidth = 2;
            ctx.strokeStyle = '#1d242a';
            ctx.stroke();
        });
    }

    function pintarTempo() {
        var t = video.currentTime, d = video.duration;
        el('tempo').textContent = fmt(t);
        el('play').textContent = video.paused || previa ? 'Tocar' : 'Pausar';
        el('barra-tudo').querySelector('.el-agulha').style.left = t / d * 100 + '%';
        var ag = el('barra-clipe').querySelector('.el-agulha');
        ag.hidden = t < est.inicio || t > est.fim;
        ag.style.left = (t - est.inicio) / (est.fim - est.inicio) * 100 + '%';
    }

    // ── Painel ───────────────────────────────────────────────────────────

    function pintarPainel() {
        if (!carregado) return;
        var trecho = el('barra-tudo').querySelector('.el-trecho');
        trecho.style.left = est.inicio / video.duration * 100 + '%';
        trecho.style.width = (est.fim - est.inicio) / video.duration * 100 + '%';
        el('trecho-txt').textContent = fmt(est.inicio) + ' a ' + fmt(est.fim) + ', final com ' + fmt(duracaoFinal());

        var marcos = el('barra-clipe').querySelector('.el-marcos');
        marcos.textContent = '';
        var lista = el('paradas');
        // Refazer a lista tiraria o foco de quem está digitando a duração.
        var editando = lista.contains(document.activeElement) && document.activeElement.tagName === 'INPUT';
        if (!editando) lista.textContent = '';
        var ativa = paradaAtiva();

        est.paradas.forEach(function (p) {
            if (dentro(p)) {
                var b = document.createElement('button');
                b.type = 'button';
                b.className = 'el-marco';
                b.style.left = (p.t - est.inicio) / (est.fim - est.inicio) * 100 + '%';
                b.setAttribute('aria-label', 'Ir para o congelamento em ' + fmt(p.t));
                b.addEventListener('pointerdown', function (e) { e.stopPropagation(); });
                b.addEventListener('click', function () { ir(p.t); });
                marcos.appendChild(b);
            }
            if (!editando) lista.appendChild(linhaParada(p, p === ativa));
        });

        pintarPropriedades(ativa);
    }

    function linhaParada(p, ativa) {
        var li = document.createElement('li');
        li.className = (ativa ? 'ativa ' : '') + (dentro(p) ? '' : 'fora');

        var irBtn = document.createElement('button');
        irBtn.type = 'button';
        irBtn.className = 'el-ir';
        irBtn.textContent = fmt(p.t) + (dentro(p) ? '' : ' (fora do trecho)');
        irBtn.addEventListener('click', function () { ir(p.t); });

        var dur = document.createElement('input');
        dur.type = 'number';
        dur.className = 'form-control form-control-sm';
        dur.min = 0.5; dur.max = 60; dur.step = 0.5;
        dur.value = p.dur;
        dur.setAttribute('aria-label', 'Segundos congelado em ' + fmt(p.t));
        dur.addEventListener('change', function () {
            var v = Math.max(0.5, Math.min(60, parseFloat(dur.value) || p.dur));
            dur.value = v;
            if (v !== p.dur) { guardar(); p.dur = v; pintarPainel(); }
        });

        var x = document.createElement('button');
        x.type = 'button';
        x.className = 'btn-close btn-sm';
        x.setAttribute('aria-label', 'Remover congelamento em ' + fmt(p.t));
        x.addEventListener('click', function () {
            guardar();
            est.paradas.splice(est.paradas.indexOf(p), 1);
            selecionada = null;
            pintarPainel();
        });

        li.append(irBtn, dur, document.createTextNode('s'), x);
        return li;
    }

    function marcaSelecionada() {
        var p = paradaAtiva();
        return p && selecionada != null ? p.marcas[selecionada] || null : null;
    }

    function pintarPropriedades() {
        var m = marcaSelecionada();
        el('props').hidden = !m;
        if (!m) return;
        el('props-titulo').textContent = NOMES[m.tipo];
        el('p-texto-linha').hidden = m.tipo !== 'nome';
        if (document.activeElement !== el('p-texto')) el('p-texto').value = m.texto || '';
        el('p-larg-linha').hidden = m.larg == null;
        if (m.larg != null) {
            var larg = el('p-larg');
            larg.min = m.tipo === 'elipse' ? 0.05 : 0.02;
            larg.max = m.tipo === 'elipse' ? 1 : 0.5;
            larg.step = 0.005;
            larg.value = m.larg;
        }
        el('p-trac-linha').hidden = ['seta', 'linha', 'elipse', 'area'].indexOf(m.tipo) < 0;
        el('p-trac').checked = !!m.tracejado;
        el('p-aberta-linha').hidden = m.tipo !== 'area';
        el('p-aberta').checked = !!m.aberta;
        el('cores').querySelectorAll('button').forEach(function (b) {
            b.setAttribute('aria-pressed', b.dataset.cor === m.cor);
        });
    }

    CORES.forEach(function (c) {
        var b = document.createElement('button');
        b.type = 'button';
        b.dataset.cor = c[0];
        b.style.background = c[0];
        b.title = c[1];
        b.setAttribute('aria-label', c[1]);
        b.addEventListener('click', function () {
            corAtual = c[0];
            mudar(function (m) { m.cor = c[0]; });
        });
        el('cores').appendChild(b);
    });

    function mudar(fn) {
        var m = marcaSelecionada();
        if (!m) return;
        guardar();
        fn(m);
        pintarPropriedades();
    }

    // Um campo contínuo (texto, controle deslizante) vira um único desfazer.
    function campoContinuo(campo, aplicar) {
        var antes = null;
        campo.addEventListener('input', function () {
            var m = marcaSelecionada();
            if (!m) return;
            if (!antes) { antes = true; guardar(); }
            aplicar(m, campo.value);
        });
        campo.addEventListener('change', function () { antes = null; });
        campo.addEventListener('blur', function () { antes = null; });
    }
    campoContinuo(el('p-texto'), function (m, v) { m.texto = v.trim() || 'Nome'; });
    campoContinuo(el('p-larg'), function (m, v) { m.larg = +v; });
    el('p-trac').addEventListener('change', function () { var v = this.checked; mudar(function (m) { m.tracejado = v; }); });
    el('p-aberta').addEventListener('change', function () { var v = this.checked; mudar(function (m) { m.aberta = v; }); });

    function apagar() {
        var p = paradaAtiva();
        if (!marcaSelecionada()) return;
        guardar();
        p.marcas.splice(selecionada, 1);
        selecionada = null;
        pintarPainel();
    }
    el('apagar').addEventListener('click', apagar);

    // ── Desenho com o ponteiro ───────────────────────────────────────────

    function escolher(f) {
        ferramenta = f;
        rascunho = null;
        document.querySelectorAll('[data-ferramenta]').forEach(function (b) {
            b.setAttribute('aria-pressed', b.dataset.ferramenta === f);
        });
        el('dica').textContent = DICAS[f];
        canvas.style.cursor = f === 'mover' ? 'default' : 'crosshair';
    }

    document.querySelectorAll('[data-ferramenta]').forEach(function (b) {
        b.addEventListener('click', function () {
            pararPrevia();
            video.pause();
            escolher(b.dataset.ferramenta);
        });
    });

    function ponto(e) {
        var c = canvas.getBoundingClientRect(), r = retangulo();
        var x = e.clientX - c.left, y = e.clientY - c.top;
        var lim = function (v) { return Math.max(0, Math.min(1, v)); };
        return { x: x, y: y, r: r, f: [lim((x - r.x) / r.w), lim((y - r.y) / r.h)] };
    }

    function distSegmento(x, y, a, b) {
        var dx = b[0] - a[0], dy = b[1] - a[1], c = dx * dx + dy * dy;
        var t = c ? Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / c)) : 0;
        return Math.hypot(x - a[0] - t * dx, y - a[1] - t * dy);
    }

    function acerta(m, x, y, r) {
        var P = m.p.map(function (p) { return [r.x + p[0] * r.w, r.y + p[1] * r.h]; });
        if (m.tipo === 'nome') {
            var c = D.caixaNome(ctx, r, m);
            return x >= c.x && x <= c.x + c.w && y >= c.y && y <= c.y + c.h;
        }
        if (m.tipo === 'coluna' || m.tipo === 'anel') {
            var l = Math.max(10, m.larg * r.h / 2);
            return Math.abs(x - P[0][0]) <= l && y <= P[0][1] + l * 0.4 && y >= (m.tipo === 'coluna' ? r.y : P[0][1] - l * 0.4);
        }
        if (m.tipo === 'elipse') {
            var e = D.geometriaElipse(m, r), dx = x - e.cx, dy = y - e.cy;
            var u = dx * Math.cos(e.ang) + dy * Math.sin(e.ang), v = -dx * Math.sin(e.ang) + dy * Math.cos(e.ang);
            return Math.pow(u / Math.max(8, e.a), 2) + Math.pow(v / Math.max(8, e.b), 2) <= 1.1;
        }
        for (var i = 1; i < P.length; i++) if (distSegmento(x, y, P[i - 1], P[i]) < 9) return true;
        if (m.tipo !== 'area' || m.aberta) return false;
        var in_ = false;
        for (var j = 0, k = P.length - 1; j < P.length; k = j++) {
            if ((P[j][1] > y) !== (P[k][1] > y) && x < (P[k][0] - P[j][0]) * (y - P[j][1]) / (P[k][1] - P[j][1]) + P[j][0]) in_ = !in_;
        }
        return in_ || distSegmento(x, y, P[P.length - 1], P[0]) < 9;
    }

    function criar(m) {
        guardar();
        var p = garantirParada();
        p.marcas.push(m);
        paradaVista = p;
        selecionada = p.marcas.length - 1;
        escolher('mover');
        pintarPainel();
    }

    function terminarArea() {
        if (!rascunho || ferramenta !== 'area') return;
        var m = rascunho;
        m.p.pop();                                   // o último ponto só seguia o mouse
        m.p = m.p.filter(function (p, i) {           // duplo clique repete o ponto
            return !i || Math.hypot(p[0] - m.p[i - 1][0], p[1] - m.p[i - 1][1]) > 0.006;
        });
        rascunho = null;
        if (m.p.length < 2) return;
        m.aberta = m.p.length === 2;
        criar(m);
    }

    canvas.addEventListener('pointerdown', function (e) {
        if (!carregado || e.button) return;
        if (previa) { pararPrevia(); return; }
        if (document.activeElement && document.activeElement !== document.body) document.activeElement.blur();
        var q = ponto(e);

        if (ferramenta === 'mover') {
            var p = paradaAtiva();
            if (!p) return;
            var atual = marcaSelecionada();
            var g = atual && pegadores(atual, q.r).find(function (h) { return Math.hypot(h.x - q.x, h.y - q.y) < 12; });
            if (!g) {
                selecionada = null;
                for (var i = p.marcas.length - 1; i >= 0; i--) {
                    if (acerta(p.marcas[i], q.x, q.y, q.r)) { selecionada = i; break; }
                }
                pintarPainel();
                if (selecionada == null) return;
            }
            arrasto = { m: p.marcas[selecionada], g: g || null, de: q.f, p0: JSON.parse(JSON.stringify(p.marcas[selecionada].p)), mexeu: false };
            canvas.setPointerCapture(e.pointerId);
            return;
        }

        video.pause();
        if (ferramenta === 'coluna' || ferramenta === 'anel') {
            criar({ tipo: ferramenta, p: [q.f], larg: 0.09, cor: corAtual });
        } else if (ferramenta === 'nome') {
            criar({ tipo: 'nome', p: [q.f], texto: 'Nome', cor: '#ffffff' });
            // Depois do clique terminar, senão o navegador tira o foco de volta.
            setTimeout(function () { el('p-texto').focus(); el('p-texto').select(); }, 0);
        } else if (ferramenta === 'area') {
            if (!rascunho) rascunho = { tipo: 'area', p: [q.f, q.f.slice()], cor: corAtual, tracejado: true, aberta: true };
            else rascunho.p.push(q.f);
        } else {
            rascunho = { tipo: ferramenta, p: [q.f, q.f.slice()], cor: corAtual, tracejado: true };
            if (ferramenta === 'elipse') rascunho.larg = 0.35;
            arrasto = { nova: true, x: q.x, y: q.y };
            canvas.setPointerCapture(e.pointerId);
        }
    });

    canvas.addEventListener('pointermove', function (e) {
        if (!carregado) return;
        var q = ponto(e);
        if (rascunho) { rascunho.p[rascunho.p.length - 1] = q.f; return; }
        if (!arrasto) return;
        if (!arrasto.mexeu) {
            if (Math.hypot((q.f[0] - arrasto.de[0]) * q.r.w, (q.f[1] - arrasto.de[1]) * q.r.h) < 3) return;
            guardar();
            arrasto.mexeu = true;
        }
        var m = arrasto.m, g = arrasto.g;
        if (!g) {
            var dx = q.f[0] - arrasto.de[0], dy = q.f[1] - arrasto.de[1];
            m.p = arrasto.p0.map(function (p) { return [p[0] + dx, p[1] + dy]; });
        } else if (g.larg && m.tipo === 'elipse') {
            var el_ = D.geometriaElipse(m, q.r);
            var v = Math.abs(-(q.x - el_.cx) * Math.sin(el_.ang) + (q.y - el_.cy) * Math.cos(el_.ang));
            m.larg = Math.max(0.05, Math.min(1, v / Math.max(1, el_.a)));
        } else if (g.larg) {
            m.larg = Math.max(0.02, Math.min(0.5, Math.abs(q.x - (q.r.x + m.p[0][0] * q.r.w)) * 2 / q.r.h));
        } else {
            m.p[g.i] = q.f;
        }
        pintarPropriedades();
    });

    function soltar(e) {
        if (arrasto && arrasto.nova && rascunho) {
            var q = ponto(e), m = rascunho, longe = Math.hypot(q.x - arrasto.x, q.y - arrasto.y) > 8;
            rascunho = null;
            if (longe && e.type === 'pointerup') criar(m);
        }
        arrasto = null;
    }
    canvas.addEventListener('pointerup', soltar);
    canvas.addEventListener('pointercancel', soltar);
    canvas.addEventListener('dblclick', terminarArea);

    // ── Controles ────────────────────────────────────────────────────────

    function alternar() {
        if (previa) { pararPrevia(); return; }
        rascunho = null;
        if (video.paused) video.play(); else ir(video.currentTime);
    }

    el('play').addEventListener('click', alternar);
    el('previa').addEventListener('click', function () { if (previa) pararPrevia(); else iniciarPrevia(); });
    el('desfazer').addEventListener('click', desfazer);
    el('congelar').addEventListener('click', function () {
        pararPrevia();
        if (paradaAtiva()) return;
        guardar();
        garantirParada();
        pintarPainel();
    });
    document.querySelectorAll('[data-passo]').forEach(function (b) {
        b.addEventListener('click', function () { ir(meio(video.currentTime) + b.dataset.passo / fps); });
    });

    el('inicio').addEventListener('click', function () {
        guardar();
        est.inicio = comeco(video.currentTime);
        if (est.fim - est.inicio < 0.5) est.fim = Math.min(video.duration, est.inicio + 30);
        if (est.fim - est.inicio < 0.5) est.inicio = Math.max(0, comeco(est.fim - 0.5));
        pintarPainel();
    });
    el('fim').addEventListener('click', function () {
        guardar();
        est.fim = Math.min(video.duration, comeco(video.currentTime) + 1 / fps);
        if (est.fim - est.inicio < 0.5) est.inicio = Math.max(0, comeco(est.fim - 30));
        if (est.fim - est.inicio < 0.5) est.fim = Math.min(video.duration, est.inicio + 0.5);
        pintarPainel();
    });

    function barra(div, limites) {
        var levar = function (e) {
            var c = div.getBoundingClientRect(), l = limites();
            ir(l[0] + Math.max(0, Math.min(1, (e.clientX - c.left) / c.width)) * (l[1] - l[0]));
        };
        div.addEventListener('pointerdown', function (e) { div.setPointerCapture(e.pointerId); levar(e); });
        div.addEventListener('pointermove', function (e) { if (div.hasPointerCapture(e.pointerId)) levar(e); });
    }
    barra(el('barra-tudo'), function () { return [0, video.duration]; });
    barra(el('barra-clipe'), function () { return [est.inicio, est.fim - 1 / fps]; });

    el('formato').addEventListener('change', function () { el('pos-linha').hidden = this.value !== 'v'; });

    document.addEventListener('keydown', function (e) {
        if (!carregado || el('progresso').open) return;
        var alvo = e.target, digita = /^(INPUT|SELECT|TEXTAREA)$/.test(alvo.tagName);
        if (digita && alvo.type !== 'checkbox' && !(alvo === el('p-texto') && (e.key === 'Enter' || e.key === 'Escape'))) return;
        if (e.key === 'Enter' && alvo === el('p-texto')) { alvo.blur(); return; }
        if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { e.preventDefault(); desfazer(); return; }
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        // Espaço e Enter num botão focado são do botão.
        if ((e.key === ' ' || e.key === 'Enter') && alvo.closest('button, label, a, input')) {
            if (!(e.key === 'Enter' && rascunho)) return;
        }
        if (e.key === ' ') { e.preventDefault(); alternar(); }
        else if (e.key === 'ArrowLeft') { e.preventDefault(); ir(meio(video.currentTime) - (e.shiftKey ? 1 : 1 / fps)); }
        else if (e.key === 'ArrowRight') { e.preventDefault(); ir(meio(video.currentTime) + (e.shiftKey ? 1 : 1 / fps)); }
        else if (e.key === 'Delete' || e.key === 'Backspace') apagar();
        else if (e.key === 'Enter') { if (rascunho) e.preventDefault(); terminarArea(); }
        else if (e.key === 'Escape') { if (alvo.blur) alvo.blur(); selecionada = null; escolher('mover'); pintarPainel(); }
    });

    // ── Exportar ─────────────────────────────────────────────────────────

    var tempoAviso = null;
    function aviso(msg, ruim) {
        var a = el('aviso');
        a.textContent = msg;
        a.classList.toggle('erro', !!ruim);
        a.hidden = false;
        clearTimeout(tempoAviso);
        tempoAviso = setTimeout(function () { a.hidden = true; }, ruim ? 9000 : 5000);
    }

    var cancelar = false;
    el('cancelar').addEventListener('click', function () { cancelar = true; });
    el('progresso').addEventListener('cancel', function (e) { e.preventDefault(); cancelar = true; });

    el('exportar').addEventListener('click', async function () {
        pararPrevia();
        video.pause();
        var total = duracaoFinal();
        if (total > MAX_SAIDA) {
            aviso('O vídeo final teria ' + fmt(total) + '. O limite é de 3 minutos: ajuste com "Início aqui" e "Fim aqui".', true);
            return;
        }
        var f = FORMATOS[el('formato').value];
        cancelar = false;
        el('progresso-barra').value = 0;
        el('progresso-txt').textContent = 'Gerando o vídeo…';
        el('progresso').showModal();
        try {
            var blob = await X.exportar({
                arquivo: arquivo,
                inicio: est.inicio, fim: est.fim,
                paradas: JSON.parse(JSON.stringify(paradasParaExportar())),
                largura: f.largura, altura: f.altura, modo: f.modo, posicao: +el('pos').value,
                som: el('som').checked,
                progresso: function (v) {
                    el('progresso-barra').value = v;
                    el('progresso-txt').textContent = 'Gerando o vídeo… ' + Math.round(v * 100) + '%';
                },
                cancelado: function () { return cancelar; }
            });
            if (!blob) { aviso('Exportação cancelada.'); return; }
            var a = document.createElement('a');
            a.href = URL.createObjectURL(blob);
            a.download = arquivo.name.replace(/\.[^.]+$/, '') + '-analise-' + f.sufixo + '.mp4';
            a.click();
            setTimeout(function () { URL.revokeObjectURL(a.href); }, 60000);
            aviso('Vídeo pronto: ' + (blob.size / 1048576).toFixed(1).replace('.', ',') + ' MB, na pasta de downloads.');
        } catch (e) {
            console.error(e);
            aviso(e.amigavel ? e.message : 'Não foi possível gerar o vídeo. Tente um trecho menor ou outro arquivo.', true);
        } finally {
            el('progresso').close();
        }
    });

    escolher('mover');
    requestAnimationFrame(pintar);
})();
