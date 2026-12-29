/* Card do jogador para redes sociais (/Jogadores/Estatisticas, "Gerar card").

   Usa a mesma janela, formatos e cabeçalho das ferramentas de /creators
   (creators-arte.js, que precisa vir antes). Os números são os da competição
   aberta no Desempenho; sem eles, os dos jogos do site. Quem escolhe o que entra
   é o CardJogadorHelper. */

    function jcFixos() { return JSON.parse(document.getElementById('jcDados').dataset.card); }
    function jcSlot() { return document.querySelector('[data-slot="desempenho"]'); }
    function jcCarregando() { var s = jcSlot(); return !!s && s.getAttribute('aria-busy') === 'true'; }

    function jcNumeros() {
        var s = jcSlot();
        return s && s.dataset.card ? JSON.parse(s.dataset.card) : jcFixos().site;
    }

    // Card da parceria aberto na janela (js/parceria-card.js); null = card do jogador
    var jcParceria = null;

    function jcAbrir() {
        jcParceria = null;
        crMostrarArte(crTituloPadrao(), '');
    }

    // A página avisa quando os números externos chegam (ou falham)
    document.addEventListener('je:desempenho', function () {
        if (document.getElementById('crArte').open) crAtualizarArte();
    });

    function crNomeArquivo() { return crArquivo(jcParceria ? ['parceria', jcParceria.titulo] : ['card', jcFixos().nome]); }

    function crAtualizarArte() {
        if (jcParceria) { pcAtualizar(jcParceria); return; }
        var prefs = crGuardarPrefs(), fixos = jcFixos(), faltam = document.getElementById('crArteFaltam');
        if (jcCarregando()) {
            crComecarArte();
            faltam.textContent = 'Carregando os números da competição…';
            return;
        }
        var n = jcNumeros();
        faltam.textContent = 'Números usados: ' + n.periodo + '.';
        var titulo = document.getElementById('crArteTitulo').value.trim() || crTituloPadrao();
        var canvas = document.getElementById('crArteCanvas');
        canvas.setAttribute('aria-label', 'Card de ' + titulo + '. ' + n.periodo + '. ' +
            n.numeros.map(function (x) { return x.nome + ': ' + x.valor; }).join(', '));
        jcDesenhar(canvas, fixos, n, titulo, prefs).catch(function () {
            crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.');
        });
    }

    // Cores do corpo. No tema do clube a tinta é a que o site já usa sobre aquela cor.
    function jcCores(tema, fixos) {
        if (tema === 'claro') return { fundo: '#e3e9f0', tinta: '#0a1628', painel: '#ffffff', trilho: '#d3dce6', barra: CR_OURO };
        if (tema === 'azul') return { fundo: '#101f38', tinta: '#ffffff', painel: 'rgba(255,255,255,.09)', trilho: 'rgba(255,255,255,.16)', barra: CR_OURO };
        var h = fixos.tinta.replace('#', '');
        var luz = parseInt(h.substr(0, 2), 16) * .3 + parseInt(h.substr(2, 2), 16) * .59 + parseInt(h.substr(4, 2), 16) * .11;
        var base = luz > 128 ? '255,255,255' : '10,22,40';
        return { fundo: fixos.cor, tinta: fixos.tinta, painel: 'rgba(' + base + ',.12)', trilho: 'rgba(' + base + ',.2)', barra: fixos.tinta };
    }

    async function jcDesenhar(canvas, fixos, n, titulo, prefs) {
        var vez = crComecarArte();
        var f = CR_FORMATOS[prefs.formato], c = jcCores(prefs.tema, fixos);
        var t = CR_TEMAS[prefs.tema === 'claro' ? 'claro' : 'azul'];
        var fontes = crFontesArte();
        var imgs = await Promise.all([crCarregarImagem(fixos.foto), crCarregarImagem(fixos.escudo)]);
        await fontes;
        if (vez !== crArteVez) return;

        canvas.width = f.w; canvas.height = f.h;
        var ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';

        var y0 = f.topo + f.cab, y1 = f.h - f.rod - f.base, H = y1 - y0;
        ctx.fillStyle = c.fundo;
        ctx.fillRect(0, y0, f.w, H);
        crDesenharFaixas(ctx, t, f, {
            titulo: titulo, subtitulo: fixos.subtitulo, escudos: [imgs[1]], assinatura: prefs.assinatura,
        }, y1);

        var m = 48, W = f.w - m * 2, vao = 28;
        var temBaixo = n.destaques.length > 0 || n.eixos.length > 2;
        var y = y0 + 62;
        ctx.textAlign = 'left'; ctx.fillStyle = c.tinta; ctx.font = crFonte(700, 36);
        ctx.fillText(crCortar(ctx, n.periodo, W), m, y);
        y += 26;

        // Foto e números principais
        var lado = temBaixo ? Math.round(Math.min(460, H * .36)) : Math.min(460, y1 - y - 40);
        if (!temBaixo) y += (y1 - y - 40 - lado) / 2;
        jcFoto(ctx, imgs[0], fixos, c, m, y, lado);
        var nx = m + lado + vao, nw = f.w - m - nx, q = n.numeros.length;
        var linhas = Math.max(1, Math.ceil(q / 2)), ah = (lado - (linhas - 1) * 20) / linhas;
        n.numeros.forEach(function (x, i) {
            var inteiro = i === q - 1 && q % 2 === 1;
            var aw = inteiro ? nw : (nw - 20) / 2;
            jcNumero(ctx, x, c, nx + (i % 2) * (aw + 20), y + Math.floor(i / 2) * (ah + 20), aw, ah);
        });
        if (temBaixo) {
            y += lado + vao;
            var h = y1 - 36 - y, metade = (W - vao) / 2;
            var radar = n.eixos.length > 2, barras = n.destaques.length > 0;
            if (radar) jcRadar(ctx, n.eixos, c, m, y, barras ? metade : W, h);
            if (barras) jcDestaques(ctx, n, c, radar ? m + metade + vao : m, y, radar ? metade : W, h);
        }
        crTerminarArte(canvas, vez);
    }

    function jcPainel(ctx, c, x, y, w, h) {
        ctx.fillStyle = c.painel;
        crCaixa(ctx, x, y, w, h, 14); ctx.fill();
    }

    function jcFoto(ctx, foto, fixos, c, x, y, lado) {
        ctx.save();
        crCaixa(ctx, x, y, lado, lado, 14); ctx.clip();
        ctx.fillStyle = '#e6ebf1';
        ctx.fillRect(x, y, lado, lado);
        if (foto) crCobrir(ctx, foto, x, y, lado, lado);
        else {
            ctx.fillStyle = '#8b9aae'; ctx.textAlign = 'center'; ctx.font = crFonte(800, lado * .42);
            ctx.fillText(fixos.numero || fixos.nome.charAt(0), x + lado / 2, y + lado * .65);
        }
        ctx.restore();
    }

    function jcNumero(ctx, x, c, px, py, w, h) {
        jcPainel(ctx, c, px, py, w, h);
        var corpo = Math.min(120, h * .56), rot = Math.min(34, h * .2);
        ctx.fillStyle = c.tinta; ctx.textAlign = 'center';
        do { ctx.font = crFonte(800, corpo); corpo -= 4; } while (corpo > 30 && ctx.measureText(x.valor).width > w - 30);
        ctx.fillText(x.valor, px + w / 2, py + h * .6);
        ctx.font = crFonte(600, rot);
        ctx.fillText(crCortar(ctx, x.nome, w - 24), px + w / 2, py + h * .6 + rot * 1.35);
    }

    function jcRadar(ctx, eixos, c, x, y, w, h) {
        jcPainel(ctx, c, x, y, w, h);
        var n = eixos.length, letra = 27;
        var cx = x + w / 2, cy = y + h / 2;
        // O raio é o que sobra depois do rótulo lateral mais comprido
        ctx.font = crFonte(600, letra);
        var rotulo = Math.max.apply(null, eixos.map(function (e, i) {
            return Math.abs(Math.cos(-Math.PI / 2 + 2 * Math.PI * i / n)) < .05 ? 0 : ctx.measureText(e.nome).width;
        }));
        var r = Math.min(h / 2 - 80, (w / 2 - rotulo - 32) / .87);
        function ponto(i, raio) {
            var a = -Math.PI / 2 + 2 * Math.PI * i / n;
            return { x: cx + raio * Math.cos(a), y: cy + raio * Math.sin(a) };
        }
        function forma(raio) {
            ctx.beginPath();
            for (var i = 0; i < n; i++) { var p = ponto(i, raio(i)); ctx.lineTo(p.x, p.y); }
            ctx.closePath();
        }
        ctx.strokeStyle = c.trilho; ctx.lineWidth = 2;
        [.25, .5, .75, 1].forEach(function (k) { forma(function () { return r * k; }); ctx.stroke(); });
        forma(function (i) { return r * Math.max(eixos[i].nota, 3) / 100; });
        ctx.save(); ctx.globalAlpha = .45; ctx.fillStyle = c.barra; ctx.fill(); ctx.restore();
        ctx.strokeStyle = c.barra; ctx.lineWidth = 5; ctx.lineJoin = 'round'; ctx.stroke();

        ctx.fillStyle = c.tinta;
        eixos.forEach(function (e, i) {
            var p = ponto(i, r + 14), dx = p.x - cx;
            ctx.textAlign = Math.abs(dx) < 8 ? 'center' : dx > 0 ? 'left' : 'right';
            // Nome e nota empilhados: em cima do radar, embaixo dele ou ao lado
            var topo = Math.abs(dx) >= 8 ? p.y - 2 : p.y < cy ? p.y - letra * 1.15 : p.y + letra;
            ctx.font = crFonte(600, letra); ctx.fillText(e.nome, p.x, topo);
            ctx.font = crFonte(800, letra + 5); ctx.fillText(String(e.nota), p.x, topo + letra * 1.08);
        });
    }

    function jcDestaques(ctx, n, c, x, y, w, h) {
        jcPainel(ctx, c, x, y, w, h);
        var p = 26, cab = 58, linha = (h - cab - 16) / n.destaques.length;
        var letra = Math.min(34, linha * .44);
        ctx.fillStyle = c.tinta; ctx.textAlign = 'left'; ctx.font = crFonte(700, 28);
        ctx.fillText(crCortar(ctx, n.rotuloDestaques, w - p * 2), x + p, y + 42);
        n.destaques.forEach(function (d, i) {
            var comBarra = d.pct !== null, topo = y + cab + linha * i;
            var base = topo + linha / 2 + (comBarra ? letra * .1 : letra * .36);
            ctx.fillStyle = c.tinta;
            ctx.font = crFonte(800, letra); ctx.textAlign = 'right';
            // Com comparação, o número da direita é o percentil que a barra mostra
            var direita = comBarra ? d.pct + '%' : d.valor, lv = ctx.measureText(direita).width;
            ctx.fillText(direita, x + w - p, base);
            // Nome comprido encolhe um pouco antes de cortar, para o valor não sumir
            var texto = comBarra ? d.nome + ': ' + d.valor : d.nome, livre = w - p * 2 - lv - 16, px = letra;
            do { ctx.font = crFonte(600, px); px -= 1; } while (px > letra * .7 && ctx.measureText(texto).width > livre);
            ctx.textAlign = 'left';
            ctx.fillText(crCortar(ctx, texto, livre), x + p, base);
            if (!comBarra) return;
            var by = base + letra * .36, bh = Math.max(8, letra * .3), bw = w - p * 2;
            ctx.fillStyle = c.trilho; crCaixa(ctx, x + p, by, bw, bh, bh / 2); ctx.fill();
            ctx.fillStyle = c.barra; crCaixa(ctx, x + p, by, Math.max(bh, bw * d.pct / 100), bh, bh / 2); ctx.fill();
        });
    }
