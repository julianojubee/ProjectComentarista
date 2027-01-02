/* Card do plano de compras para redes sociais (/DiretorEsportivo, "Gerar card").

   Usa a janela de creators-arte.js e as peças de jogador-card.js, que precisam vir
   antes: as duas funções que a janela chama (crNomeArquivo e crAtualizarArte) são
   redefinidas aqui. Os dados chegam prontos no botão (Views/DiretorEsportivo/Index). */

    function plDados() { return JSON.parse(document.getElementById('plAbrir').dataset.card); }

    function crNomeArquivo() { return crArquivo(['plano de compras', plDados().time]); }

    function crAtualizarArte() {
        var prefs = crGuardarPrefs(), d = plDados();
        var titulo = document.getElementById('crArteTitulo').value.trim() || crTituloPadrao();
        var canvas = document.getElementById('crArteCanvas');
        canvas.setAttribute('aria-label', 'Card de ' + titulo + '. ' + d.subtitulo + '. ' + d.compras.map(function (j) {
            return j.nome + ', ' + j.funcao + ': ' + j.valor + ', nota ' + j.nota;
        }).join('. '));
        plDesenhar(canvas, d, jcCores(prefs.tema, d), titulo, prefs).catch(function () {
            crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.');
        });
    }

    // Maior corpo, até px, em que o texto cabe; no mínimo, corta
    function plTexto(ctx, texto, peso, px, min, x, y, largura) {
        do { ctx.font = crFonte(peso, px); px -= 1; } while (px >= min && ctx.measureText(texto).width > largura);
        ctx.fillText(crCortar(ctx, texto, largura), x, y);
    }

    async function plDesenhar(canvas, d, c, titulo, prefs) {
        var vez = crComecarArte();
        var f = CR_FORMATOS[prefs.formato], t = CR_TEMAS[prefs.tema === 'claro' ? 'claro' : 'azul'];
        var fontes = crFontesArte();
        var imgs = await Promise.all([d.escudo].concat(d.compras.map(function (j) { return j.foto; })).map(crCarregarImagem));
        await fontes;
        if (vez !== crArteVez) return;

        canvas.width = f.w; canvas.height = f.h;
        var ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';

        var y0 = f.topo + f.cab, y1 = f.h - f.rod - f.base, m = 48, W = f.w - m * 2, vao = 20;
        ctx.fillStyle = c.fundo;
        ctx.fillRect(0, y0, f.w, y1 - y0);
        crDesenharFaixas(ctx, t, f, {
            titulo: titulo, subtitulo: d.subtitulo, escudos: [imgs[0]], assinatura: prefs.assinatura,
        }, y1);

        // De baixo para cima: a legenda, quem sai, os totais e, no que sobra, os reforços
        ctx.fillStyle = c.tinta; ctx.textAlign = 'left';
        plTexto(ctx, d.legenda, 600, 28, 22, m, y1 - 24, W);
        if (d.vendas) plTexto(ctx, d.vendas, 700, 30, 24, m, y1 - 60, W);
        var n = d.compras.length, apertado = n > 5;
        var totalH = apertado ? 104 : 130, totalY = y1 - (d.vendas ? 104 : 66) - totalH, aw = (W - vao * (d.totais.length - 1)) / d.totais.length;
        d.totais.forEach(function (x, i) { jcNumero(ctx, x, c, m + i * (aw + vao), totalY, aw, totalH); });

        var topo = y0 + (apertado ? 20 : 32), fresta = apertado ? 10 : vao;
        var h = Math.min(250, (totalY - vao - topo - fresta * (n - 1)) / n);
        // Com poucos reforços a lista fica no meio do espaço, em vez de colada no cabeçalho
        var y = topo + (totalY - vao - topo - n * h - (n - 1) * fresta) / 2;
        d.compras.forEach(function (j, i) { plReforco(ctx, j, imgs[i + 1], c, m, y + i * (h + fresta), W, h); });
        crTerminarArte(canvas, vez);
    }

    function plReforco(ctx, j, foto, c, x, y, w, h) {
        jcPainel(ctx, c, x, y, w, h);
        var p = Math.min(22, h * .12), lado = h - p * 2, notaW = 170, valorW = 250;
        jcFoto(ctx, foto, { nome: j.nome }, c, x + p, y + p, lado);

        var tx = x + p + lado + 28, livre = x + w - notaW - valorW - 20 - tx, meio = y + h / 2;
        var nome = Math.min(62, h * .38), apoio = Math.min(36, h * .26);
        ctx.fillStyle = c.tinta; ctx.textAlign = 'left';
        plTexto(ctx, j.nome, 800, nome, nome * .65, tx, meio - apoio * .1, livre);
        plTexto(ctx, j.funcao + ', ' + j.clube, 600, apoio, apoio * .75, tx, meio + apoio * 1.15, livre);

        ctx.textAlign = 'center';
        plTexto(ctx, j.valor, 800, nome * .9, 26, x + w - notaW - valorW / 2, meio + nome * .3, valorW - 20);
        var nx = x + w - notaW / 2;
        ctx.fillStyle = c.trilho;
        ctx.fillRect(x + w - notaW, y + h * .18, 2, h * .64);
        ctx.fillStyle = c.tinta;
        var corpo = Math.min(96, h * .46);
        plTexto(ctx, String(j.nota), 800, corpo, 30, nx, meio + (j.ganho ? corpo * .18 : corpo * .36), notaW - 24);
        if (j.ganho) plTexto(ctx, j.ganho, 700, apoio, 18, nx, meio + corpo * .18 + apoio * 1.15, notaW - 16);
    }

    document.getElementById('plAbrir').addEventListener('click', function () { crMostrarArte(crTituloPadrao(), ''); });
