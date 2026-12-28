/* Imagem da seleção para redes sociais (/creators/selecao).

   Desenha num <canvas> os 11 que estão no campo da tela e entrega em PNG:
   baixar, copiar ou compartilhar direto do celular. Tudo no navegador; as fotos
   vêm do MediaProxy (mesma origem), senão o canvas não deixaria exportar.

   Formatos, cabeçalho e a janela são comuns às outras ferramentas
   (creators-arte.js, que precisa vir antes).

   crDispor também é usado pelo campo da tela (creators-selecao.js): o que a
   pessoa monta e o que sai na imagem têm a mesma disposição.

   Precisa vir antes de creators-selecao.js. */

    const CR_FIG_ALTURA = 1.27; // altura da figurinha em relação à largura (foto + nome)

    // Onde fica cada figurinha num campo de W × H, e o maior tamanho em que
    // nenhuma cobre a outra. As coordenadas do cadastro foram feitas para
    // bolinhas pequenas (goleiro e zagueiro quase colados); aqui a ordem das
    // linhas é mantida e a distância entre elas é recalculada.
    function crDispor(posicoes, W, H, maximo) {
        var itens = posicoes.map(function (p, i) { return { i: i, x: p.x, y: p.y }; })
            .sort(function (a, b) { return a.y - b.y; });
        var linhas = [];
        itens.forEach(function (it) {
            var ult = linhas[linhas.length - 1];
            if (ult && it.y - ult[0].y <= 6) ult.push(it); else linhas.push([it]);
        });

        var ultimo = null;
        for (var w = Math.floor(maximo); w >= 40; w -= 1) {
            ultimo = tentar(w);
            if (ultimo.coube) break;
        }
        return ultimo;

        function tentar(w) {
            var h = w * CR_FIG_ALTURA, coube = true, postos = [], anterior = 0;
            linhas.forEach(function (linha, k) {
                var xs = espalhar(linha, w);
                if (!xs) { coube = false; xs = linha.map(function (it) { return { it: it, cx: it.x / 100 * W }; }); }
                xs.forEach(function (o) { o.desvio = (o.it.y - linha[0].y) / 100 * H * .7; o.linha = k; });
                var topo = k === 0 ? h / 2 : anterior + h * .4;
                xs.forEach(function (o) {
                    postos.forEach(function (p) {
                        if (Math.abs(p.cx - o.cx) < w * 1.04) topo = Math.max(topo, p.cy + h * 1.05 - o.desvio);
                    });
                });
                xs.forEach(function (o) { o.cy = topo + o.desvio; });
                anterior = topo;
                postos = postos.concat(xs);
            });
            var fim = Math.max.apply(null, postos.map(function (p) { return p.cy; })) + h / 2;
            var folga = H - fim;
            if (folga < 0) coube = false;
            var passo = linhas.length > 1 ? Math.max(0, folga) / (linhas.length - 1) : 0;
            var pontos = [];
            postos.forEach(function (p) { pontos[p.it.i] = { x: p.cx, y: p.cy + passo * p.linha }; });
            return { coube: coube, largura: w, altura: h, pontos: pontos };
        }

        // Afasta quem ficaria encostado na mesma linha, sem sair do campo
        function espalhar(linha, w) {
            var min = w * 1.05;
            var o = linha.slice().sort(function (a, b) { return a.x - b.x; })
                .map(function (it) { return { it: it, cx: it.x / 100 * W }; });
            if ((o.length - 1) * min + w > W) return null;
            var centro = (o[0].cx + o[o.length - 1].cx) / 2;
            for (var i = 1; i < o.length; i++) o[i].cx = Math.max(o[i].cx, o[i - 1].cx + min);
            var desloca = centro - (o[0].cx + o[o.length - 1].cx) / 2;
            desloca = Math.max(desloca, w / 2 - o[0].cx);
            desloca = Math.min(desloca, W - w / 2 - o[o.length - 1].cx);
            o.forEach(function (p) { p.cx += desloca; });
            return o[0].cx < w / 2 - 1 ? null : o;
        }
    }

    // Letra do nome em relação à largura da figurinha: nome comprido encolhe
    function crLetraNome(nome) {
        return Math.max(.115, Math.min(.185, 2.05 / Math.max(1, String(nome || '').length)));
    }

    async function crDesenharArte(canvas, dados) {
        var vez = crComecarArte();
        var f = CR_FORMATOS[dados.formato], t = CR_TEMAS[dados.tema];
        var fontes = crFontesArte();
        var carregadas = await Promise.all(dados.jogadores.map(function (j) {
            return Promise.all([crCarregarImagem(j.foto), crCarregarImagem(j.escudo)]);
        }));
        await fontes;
        if (vez !== crArteVez) return;

        canvas.width = f.w; canvas.height = f.h;
        var ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';

        var campoY = f.topo + f.cab, campoFim = f.h - f.rod - f.base;
        crDesenharCampo(ctx, t, f.w, campoY, campoFim);
        crDesenharFaixas(ctx, t, f, dados, campoFim);

        var mx = 30, my = 28;
        var disp = crDispor(dados.posicoes, f.w - mx * 2, campoFim - campoY - my * 2, 205);
        dados.jogadores.forEach(function (j, i) {
            var p = disp.pontos[j.posicao];
            crDesenharFigurinha(ctx, j, carregadas[i][0], carregadas[i][1],
                mx + p.x - disp.largura / 2, campoY + my + p.y - disp.altura / 2, disp.largura, disp.altura);
        });

        crTerminarArte(canvas, vez);
    }

    function crDesenharCampo(ctx, t, W, y0, y1) {
        var H = y1 - y0, n = 9;
        for (var i = 0; i < n; i++) {
            ctx.fillStyle = i % 2 ? t.b : t.a;
            ctx.fillRect(0, Math.floor(y0 + H * i / n), W, Math.ceil(H / n) + 1);
        }
        ctx.save();
        ctx.beginPath(); ctx.rect(0, y0, W, H); ctx.clip();
        ctx.strokeStyle = t.linha; ctx.lineWidth = 4;
        var m = 20, larg = W - 2 * m, meio = y0 + H / 2;
        ctx.strokeRect(m, y0 + m, larg, H - 2 * m);
        ctx.beginPath(); ctx.moveTo(m, meio); ctx.lineTo(W - m, meio); ctx.stroke();
        ctx.beginPath(); ctx.arc(W / 2, meio, W * .13, 0, Math.PI * 2); ctx.stroke();
        var aw = larg * .56, ah = H * .15, pw = larg * .26, ph = H * .055;
        ctx.strokeRect(W / 2 - aw / 2, y0 + m, aw, ah);
        ctx.strokeRect(W / 2 - pw / 2, y0 + m, pw, ph);
        ctx.strokeRect(W / 2 - aw / 2, y1 - m - ah, aw, ah);
        ctx.strokeRect(W / 2 - pw / 2, y1 - m - ph, pw, ph);
        ctx.restore();
    }

    function crDesenharFigurinha(ctx, j, foto, escudo, x, y, w, h) {
        var b = w * .035, r = w * .06, fotoH = w - b, nomeH = h - fotoH - b;
        ctx.save();
        ctx.shadowColor = 'rgba(6,14,28,.42)'; ctx.shadowBlur = w * .09; ctx.shadowOffsetY = w * .035;
        ctx.fillStyle = '#ffffff';
        crCaixa(ctx, x, y, w, h, r); ctx.fill();
        ctx.restore();

        ctx.save();
        crCaixa(ctx, x + b, y + b, w - 2 * b, h - 2 * b, r * .6); ctx.clip();
        ctx.fillStyle = '#e6ebf1';
        ctx.fillRect(x, y, w, h);
        if (foto) crCobrir(ctx, foto, x + b, y + b, w - 2 * b, fotoH - b);
        else {
            ctx.fillStyle = '#8b9aae'; ctx.textAlign = 'center'; ctx.font = crFonte(800, w * .42);
            ctx.fillText(j.numero || j.sigla, x + w / 2, y + fotoH * .66);
        }
        ctx.fillStyle = CR_MARINHO;
        ctx.fillRect(x, y + fotoH, w, h);
        // Posição, no canto da foto
        ctx.font = crFonte(800, w * .125);
        var lp = ctx.measureText(j.sigla).width + w * .1;
        ctx.fillStyle = CR_OURO;
        ctx.fillRect(x + b, y + b, lp, w * .165);
        ctx.fillStyle = CR_MARINHO; ctx.textAlign = 'left';
        ctx.fillText(j.sigla, x + b + w * .05, y + b + w * .127);
        ctx.restore();

        if (escudo) {
            var e = w * .27, k = Math.min(e / escudo.naturalWidth, e / escudo.naturalHeight);
            var ew = escudo.naturalWidth * k, eh = escudo.naturalHeight * k;
            ctx.save();
            ctx.shadowColor = 'rgba(255,255,255,.95)'; ctx.shadowBlur = w * .05;
            ctx.drawImage(escudo, x + w - b * 2 - ew, y + fotoH - eh - b, ew, eh);
            ctx.restore();
        }

        var px = w * crLetraNome(j.nome);
        ctx.font = crFonte(700, px);
        ctx.fillStyle = '#ffffff'; ctx.textAlign = 'center';
        ctx.fillText(crCortar(ctx, j.nome, w - b * 4), x + w / 2, y + fotoH + nomeH / 2 + px * .35);
    }

    // ── Janela ────────────────────────────────────────────────────────────
    function crAbrirArte() {
        var faltam = crSlots().filter(function (s) { return s.dataset.vazio === '1'; }).length;
        crMostrarArte(crLer('titulo') || crTituloPadrao(), !faltam ? ''
            : faltam === 1 ? 'Falta 1 posição. Ela fica de fora da imagem.'
                : 'Faltam ' + faltam + ' posições. Elas ficam de fora da imagem.');
    }

    function crAtualizarArte() {
        var campo = crCampo();
        var prefs = crGuardarPrefs();
        var titulo = document.getElementById('crArteTitulo').value.trim() || crTituloPadrao();
        crGuardar('titulo', titulo);
        campo.dataset.tema = prefs.tema;

        var slots = crSlots(), jogadores = [];
        slots.forEach(function (s, i) {
            if (s.dataset.vazio === '1' || !s.dataset.info) return;
            var d = JSON.parse(s.dataset.info);
            jogadores.push({ posicao: i, nome: d.nome, numero: d.numero, foto: d.foto, escudo: d.escudo, sigla: s.dataset.sigla });
        });
        var canvas = document.getElementById('crArteCanvas');
        canvas.setAttribute('aria-label', titulo + ': ' + jogadores.map(function (j) { return j.nome; }).join(', '));
        crDesenharArte(canvas, {
            titulo: titulo, subtitulo: campo.dataset.competicao, selo: campo.dataset.formacao,
            assinatura: prefs.assinatura, tema: prefs.tema, formato: prefs.formato,
            posicoes: crPosicoes(), jogadores: jogadores,
        }).catch(function () { crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.'); });
    }

    function crNomeArquivo() { return crArquivo(['selecao', crCampo().dataset.competicao]); }

    // O campo da tela já abre na cor escolhida para a imagem
    document.addEventListener('DOMContentLoaded', function () {
        if (document.getElementById('crArte')) crCampo().dataset.tema = crPrefs().tema;
    });
