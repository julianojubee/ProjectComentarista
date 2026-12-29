/* Card da dupla ou do trio (/Jogadores/Estatisticas, seção Parcerias, "Gerar card").

   Usa a janela de creators-arte.js e as peças de jogador-card.js, que precisam vir
   antes. Os números chegam prontos no botão (Views/Jogadores/_Parcerias). */

    function pcAbrir(dados) {
        jcParceria = dados;
        crMostrarArte(dados.titulo, dados.sem ? '' : 'Poucos jogos sem a dupla ou o trio completo: o card mostra só os números juntos.');
    }

    function pcAtualizar(d) {
        var prefs = crGuardarPrefs(), fixos = jcFixos();
        var titulo = document.getElementById('crArteTitulo').value.trim() || d.titulo;
        var canvas = document.getElementById('crArteCanvas');
        canvas.setAttribute('aria-label', 'Card de ' + titulo + '. ' + d.linhas.map(function (l) {
            return l.nome + ': ' + l.com + ' juntos' + (l.sem ? ', ' + l.sem + ' sem' : '');
        }).join('. '));
        // Dupla de mais de um time fica com a cor do clube atual, que a página já usa
        var cores = jcCores(prefs.tema, d.cor ? d : fixos);
        pcDesenhar(canvas, d, cores, titulo, prefs).catch(function () {
            crAvisoArte('Não deu para montar a imagem. Feche esta janela e tente de novo.');
        });
    }

    async function pcDesenhar(canvas, d, c, titulo, prefs) {
        var vez = crComecarArte();
        var f = CR_FORMATOS[prefs.formato], t = CR_TEMAS[prefs.tema === 'claro' ? 'claro' : 'azul'];
        var fontes = crFontesArte();
        var imgs = await Promise.all([d.escudo].concat(d.fotos.map(function (p) { return p.foto; })).map(crCarregarImagem));
        await fontes;
        if (vez !== crArteVez) return;

        canvas.width = f.w; canvas.height = f.h;
        var ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.textBaseline = 'alphabetic';

        var y0 = f.topo + f.cab, y1 = f.h - f.rod - f.base, H = y1 - y0, m = 48, W = f.w - m * 2;
        ctx.fillStyle = c.fundo;
        ctx.fillRect(0, y0, f.w, H);
        crDesenharFaixas(ctx, t, f, {
            titulo: titulo, subtitulo: d.subtitulo, escudos: [imgs[0]], assinatura: prefs.assinatura,
        }, y1);

        // Deitado: fotos à esquerda e números à direita. Nos outros, um embaixo do outro.
        var deitado = f.w > f.h, pessoas = imgs.slice(1), n = pessoas.length, vao = 24, nome = 62;
        var areaW = deitado ? W * .44 : W;
        var colunas = deitado && n > 2 ? 2 : n, fileiras = Math.ceil(n / colunas);
        var altura = deitado ? (H - 80 - vao * (fileiras - 1)) / fileiras - nome : H * .34 - nome;
        var lado = Math.min((areaW - vao * (colunas - 1)) / colunas, altura);
        var blocoH = fileiras * (lado + nome) + vao * (fileiras - 1);
        var fy = deitado ? y0 + (H - blocoH) / 2 : y0 + 36;
        pessoas.forEach(function (img, i) {
            var fila = Math.floor(i / colunas), naFila = Math.min(colunas, n - fila * colunas);
            var x = m + (areaW - naFila * lado - (naFila - 1) * vao) / 2 + (i % colunas) * (lado + vao);
            var y = fy + fila * (lado + nome + vao);
            jcFoto(ctx, img, { nome: d.fotos[i].nome }, c, x, y, lado);
            ctx.fillStyle = c.tinta; ctx.textAlign = 'center';
            var px = 40;
            do { ctx.font = crFonte(700, px); px -= 2; } while (px > 26 && ctx.measureText(d.fotos[i].nome).width > lado);
            ctx.fillText(crCortar(ctx, d.fotos[i].nome, lado), x + lado / 2, y + lado + 44);
        });

        var tx = deitado ? m + areaW + 40 : m, ty = deitado ? y0 + 40 : fy + blocoH + 20;
        pcTabela(ctx, d, c, tx, ty, f.w - m - tx, y1 - 30 - ty);
        crTerminarArte(canvas, vez);
    }

    function pcTabela(ctx, d, c, x, y, w, h) {
        jcPainel(ctx, c, x, y, w, h);
        var p = 28, cab = 92, rod = 52, col = Math.min(230, w * .25);
        var xSem = x + w - p - col / 2, xCom = d.sem ? xSem - col - 12 : xSem;

        function cabeca(cx, cima, baixo) {
            ctx.textAlign = 'center';
            var px = 32;
            do { ctx.font = crFonte(800, px); px -= 1; } while (px > 22 && ctx.measureText(cima).width > col);
            ctx.fillText(crCortar(ctx, cima, col), cx, y + 42);
            ctx.font = crFonte(600, 28);
            ctx.fillText(baixo, cx, y + 74);
        }
        ctx.fillStyle = c.tinta;
        cabeca(xCom, 'Juntos', d.juntos);
        if (d.sem) cabeca(xSem, d.rotuloSem, d.sem);

        var linha = (h - cab - rod) / d.linhas.length, letra = Math.min(38, linha * .48), numero = Math.min(66, linha * .74);
        var livre = xCom - col / 2 - x - p - 10;
        d.linhas.forEach(function (l, i) {
            var topo = y + cab + linha * i, meio = topo + linha / 2, px = letra;
            ctx.fillStyle = c.trilho;
            ctx.fillRect(x + p, topo, w - p * 2, 2);
            ctx.fillStyle = c.tinta; ctx.textAlign = 'left';
            do { ctx.font = crFonte(600, px); px -= 1; } while (px > letra * .7 && ctx.measureText(l.nome).width > livre);
            ctx.fillText(crCortar(ctx, l.nome, livre), x + p, meio + letra * .36);
            ctx.textAlign = 'center';
            ctx.font = crFonte(800, numero);
            ctx.fillText(l.com, xCom, meio + numero * .36);
            if (!d.sem) return;
            ctx.font = crFonte(600, numero * .72);
            ctx.fillText(l.sem, xSem, meio + numero * .26);
        });
        ctx.textAlign = 'left'; ctx.font = crFonte(600, 27);
        ctx.fillText(crCortar(ctx, d.rodape, w - p * 2), x + p, y + h - 18);
    }
