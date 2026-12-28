/* Imagem para redes sociais: a parte comum às ferramentas de /creators
   (Seleção, Escalações e Tier list). Formatos, cores, cabeçalho da marca e a
   janela com baixar, copiar e compartilhar (Views/Creators/_ImagemParaPostar).

   Tudo no navegador; as imagens vêm do MediaProxy (mesma origem), senão o
   canvas não deixaria exportar.

   Cada ferramenta define duas funções globais que a janela chama:
     crAtualizarArte() — redesenha o canvas com o que está marcado;
     crNomeArquivo()   — nome do PNG baixado.
   Precisa vir antes do script da ferramenta. */

    // ── Formatos e cores ──────────────────────────────────────────────────
    // topo/base: respiro que a interface dos Stories cobre
    const CR_FORMATOS = {
        feed: { w: 1080, h: 1350, topo: 0, cab: 220, rod: 66, base: 0 },
        stories: { w: 1080, h: 1920, topo: 150, cab: 250, rod: 70, base: 170 },
        quadrado: { w: 1080, h: 1080, topo: 0, cab: 168, rod: 54, base: 0 },
        largo: { w: 1920, h: 1080, topo: 0, cab: 150, rod: 54, base: 0 },
    };
    // As mesmas cores do campo da tela da Seleção (creators-selecao.css, [data-tema])
    const CR_TEMAS = {
        verde: { a: '#1f7040', b: '#1b663a', linha: 'rgba(255,255,255,.42)', faixa: '#0a1628', texto: '#ffffff', apoio: '#c3cede' },
        azul: { a: '#17356a', b: '#142f5f', linha: 'rgba(233,196,92,.5)', faixa: '#0a1628', texto: '#ffffff', apoio: '#c3cede' },
        claro: { a: '#e3e9f0', b: '#d9e1ea', linha: '#a3b3c6', faixa: '#ffffff', texto: '#0a1628', apoio: '#47566b' },
    };
    const CR_OURO = '#d4a520', CR_MARINHO = '#0a1628';

    let crArteBlob = null;
    let crArteVez = 0; // só o desenho mais recente vale
    const crImagens = {};

    function crCarregarImagem(src) {
        if (!src) return Promise.resolve(null);
        if (!crImagens[src]) {
            crImagens[src] = new Promise(function (ok) {
                var img = new Image();
                img.onload = function () { ok(img.naturalWidth ? img : null); };
                img.onerror = function () { delete crImagens[src]; ok(null); };
                img.src = src;
            });
        }
        return crImagens[src];
    }

    function crFonte(peso, px) { return peso + ' ' + px + 'px "Barlow Condensed", Arial, sans-serif'; }

    function crCortar(ctx, texto, largura) {
        if (ctx.measureText(texto).width <= largura) return texto;
        while (texto.length > 1 && ctx.measureText(texto + '…').width > largura) texto = texto.slice(0, -1);
        return texto.trimEnd() + '…';
    }

    // Título em até duas linhas, no maior corpo que couber
    function crTitulo(ctx, texto, largura, altura) {
        for (var px = 104; px >= 40; px -= 2) {
            ctx.font = crFonte(800, px);
            var linhas = [''];
            texto.split(/\s+/).forEach(function (p) {
                var atual = linhas[linhas.length - 1];
                var junto = atual ? atual + ' ' + p : p;
                if (atual && ctx.measureText(junto).width > largura) linhas.push(p);
                else linhas[linhas.length - 1] = junto;
            });
            var cabe = linhas.length <= 2 && linhas.length * px * .95 <= altura &&
                linhas.every(function (l) { return ctx.measureText(l).width <= largura; });
            if (cabe || px === 40) {
                return { px: px, linhas: linhas.slice(0, 2).map(function (l) { return crCortar(ctx, l, largura); }) };
            }
        }
    }

    // As fontes da marca precisam estar prontas antes de medir texto no canvas
    function crFontesArte() {
        if (!document.fonts) return Promise.resolve();
        return Promise.all([600, 700, 800].map(function (p) {
            return document.fonts.load(crFonte(p, 40), 'Aãçé0').catch(function () { });
        }));
    }

    // Começa um desenho novo: o anterior, se ainda carregava imagem, é descartado
    function crComecarArte() {
        crArteBlob = null;
        crBotoesArte(false);
        return ++crArteVez;
    }

    function crTerminarArte(canvas, vez) {
        canvas.toBlob(function (blob) {
            if (vez !== crArteVez) return;
            crArteBlob = blob;
            crBotoesArte(!!blob);
        }, 'image/png');
    }

    // Cabeçalho com o corte diagonal dourado da marca, e o rodapé. No canto
    // dourado vai dados.selo (texto curto) ou dados.escudos (até duas imagens).
    function crDesenharFaixas(ctx, t, f, dados, campoFim) {
        var fundo = f.topo + f.cab, W = f.w, x = 48;
        ctx.fillStyle = t.faixa;
        ctx.fillRect(0, 0, W, fundo);
        ctx.fillRect(0, campoFim, W, f.h - campoFim);

        ctx.fillStyle = CR_OURO;
        ctx.beginPath();
        ctx.moveTo(W - 225, 0); ctx.lineTo(W, 0); ctx.lineTo(W, fundo);
        ctx.lineTo(W - 225 - fundo * .3, fundo); ctx.closePath(); ctx.fill();

        var limite = W - 225 - fundo * .3 - x - 24;
        var sub = f.cab < 200 ? 32 : 38;
        var tit = crTitulo(ctx, dados.titulo, limite, f.cab - sub - 62);
        var bloco = tit.linhas.length * tit.px * .95 + sub * 1.3;
        var y = f.topo + (f.cab - bloco) / 2;
        ctx.textAlign = 'left';
        ctx.fillStyle = t.texto;
        ctx.font = crFonte(800, tit.px);
        tit.linhas.forEach(function (l) { y += tit.px * .95; ctx.fillText(l, x, y - tit.px * .14); });
        ctx.fillStyle = t.apoio;
        ctx.font = crFonte(600, sub);
        ctx.fillText(crCortar(ctx, dados.subtitulo, limite), x, y + sub * 1.08);

        ctx.fillStyle = CR_MARINHO;
        var escudos = (dados.escudos || []).filter(Boolean), meio = f.topo + f.cab / 2;
        if (escudos.length) {
            var lado = escudos.length > 1 ? 98 : 124;
            escudos.forEach(function (img, i) {
                var k = Math.min(lado / img.naturalWidth, lado / img.naturalHeight);
                var cx = W - 24 - lado / 2 - (escudos.length - 1 - i) * (lado + 12);
                ctx.drawImage(img, cx - img.naturalWidth * k / 2, meio - img.naturalHeight * k / 2,
                    img.naturalWidth * k, img.naturalHeight * k);
            });
        } else if (dados.selo) {
            ctx.textAlign = 'right';
            var px = 72;
            do { ctx.font = crFonte(800, px); px -= 2; } while (ctx.measureText(dados.selo).width > 215);
            ctx.fillText(dados.selo, W - 34, meio + px * .36);
        }

        ctx.textAlign = 'right';
        var ry = campoFim + f.rod / 2 + 11;
        ctx.font = crFonte(700, 32);
        ctx.fillStyle = t.texto;
        ctx.fillText('analisedecraque.cloud', W - x, ry);
        ctx.textAlign = 'left';
        if (dados.assinatura) ctx.fillText(crCortar(ctx, dados.assinatura, 560), x, ry);
    }

    function crCaixa(ctx, x, y, w, h, r) {
        ctx.beginPath();
        ctx.moveTo(x + r, y);
        ctx.arcTo(x + w, y, x + w, y + h, r); ctx.arcTo(x + w, y + h, x, y + h, r);
        ctx.arcTo(x, y + h, x, y, r); ctx.arcTo(x, y, x + w, y, r);
        ctx.closePath();
    }

    // object-fit: cover, com a sobra tirada de baixo (o rosto fica em cima)
    function crCobrir(ctx, img, x, y, w, h) {
        var k = Math.max(w / img.naturalWidth, h / img.naturalHeight);
        var sw = w / k, sh = h / k;
        ctx.drawImage(img, (img.naturalWidth - sw) / 2, 0, sw, sh, x, y, w, h);
    }

    // ── Janela ────────────────────────────────────────────────────────────
    // O @ vale para todas as ferramentas; tema e formato, para cada uma.
    // Os campos soltos tema/formato são os que a Seleção já gravava.
    function crLerPrefs() {
        try { return JSON.parse(localStorage.getItem('crSelecaoArte') || '{}') || {}; } catch (e) { return {}; }
    }

    function crOpcaoArte(nome, valor) {
        var opcoes = Array.prototype.slice.call(document.querySelectorAll('#crArte input[name="' + nome + '"]'));
        return (opcoes.find(function (o) { return o.value === valor; }) || opcoes[0]).value;
    }

    function crPrefs() {
        var p = crLerPrefs(), ferramenta = document.getElementById('crArte').dataset.ferramenta;
        return {
            tema: crOpcaoArte('crTema', (p.temas || {})[ferramenta] || p.tema),
            formato: crOpcaoArte('crFormato', (p.formatos || {})[ferramenta] || p.formato),
            assinatura: typeof p.assinatura === 'string' ? p.assinatura : '',
        };
    }

    // Lê o que está marcado na janela, guarda e devolve
    function crGuardarPrefs() {
        var p = crLerPrefs(), formatos = p.formatos || {}, temas = p.temas || {};
        var ferramenta = document.getElementById('crArte').dataset.ferramenta;
        var novo = {
            tema: crMarcado('crTema'), formato: crMarcado('crFormato'),
            assinatura: document.getElementById('crArteAssinatura').value.trim(),
        };
        formatos[ferramenta] = novo.formato;
        temas[ferramenta] = novo.tema;
        try {
            localStorage.setItem('crSelecaoArte', JSON.stringify({
                assinatura: novo.assinatura, tema: p.tema, formato: p.formato, temas: temas, formatos: formatos,
            }));
        } catch (e) { /* aba privada etc. */ }
        return novo;
    }

    function crMarcado(nome) { return document.querySelector('#crArte input[name="' + nome + '"]:checked').value; }

    function crTituloPadrao() { return document.getElementById('crArteTitulo').defaultValue; }

    // Abre a janela com as preferências marcadas e pede o desenho à ferramenta
    function crMostrarArte(titulo, faltam) {
        var p = crPrefs();
        document.querySelector('#crArte input[name="crFormato"][value="' + p.formato + '"]').checked = true;
        document.querySelector('#crArte input[name="crTema"][value="' + p.tema + '"]').checked = true;
        document.getElementById('crArteAssinatura').value = p.assinatura;
        document.getElementById('crArteTitulo').value = titulo;
        document.getElementById('crArteFaltam').textContent = faltam || '';
        crAvisoArte('');
        document.getElementById('crArte').showModal();
        crAtualizarArte();
    }

    function crArquivo(partes) {
        return partes.concat(crMarcado('crFormato')).join('-').normalize('NFD')
            .replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, '-') + '.png';
    }

    function crBotoesArte(prontos) {
        document.querySelectorAll('#crArte [data-pronta]').forEach(function (b) { b.disabled = !prontos; });
    }

    function crAvisoArte(texto) { document.getElementById('crArteAviso').textContent = texto; }

    function crBaixarArte() {
        if (!crArteBlob) return;
        var url = URL.createObjectURL(crArteBlob);
        var a = document.createElement('a');
        a.href = url; a.download = crNomeArquivo();
        document.body.appendChild(a); a.click(); a.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 10000);
        crAvisoArte('Imagem baixada.');
    }

    async function crCopiarArte() {
        if (!crArteBlob) return;
        try {
            await navigator.clipboard.write([new ClipboardItem({ 'image/png': crArteBlob })]);
            crAvisoArte('Imagem copiada. Agora é só colar no post.');
        } catch (e) { crAvisoArte('O navegador não deixou copiar. Use Baixar imagem.'); }
    }

    async function crCompartilharArte() {
        if (!crArteBlob) return;
        try {
            await navigator.share({ files: [new File([crArteBlob], crNomeArquivo(), { type: 'image/png' })] });
        } catch (e) {
            if (e.name !== 'AbortError') crAvisoArte('Não deu para compartilhar daqui. Use Baixar imagem.');
        }
    }

    document.addEventListener('DOMContentLoaded', function () {
        var dlg = document.getElementById('crArte');
        if (!dlg) return;
        // Compartilhar e copiar só aparecem onde o navegador faz isso com imagem
        var pode = false;
        try { pode = !!navigator.canShare && navigator.canShare({ files: [new File(['x'], 'x.png', { type: 'image/png' })] }); } catch (e) { pode = false; }
        document.getElementById('crArteCompartilhar').hidden = !pode;
        document.getElementById('crArteCopiar').hidden = !(window.ClipboardItem && navigator.clipboard && navigator.clipboard.write);

        var espera = null;
        dlg.addEventListener('input', function (ev) {
            crAvisoArte('');
            clearTimeout(espera);
            if (ev.target.type === 'radio') crAtualizarArte();
            else { crArteVez++; crBotoesArte(false); espera = setTimeout(crAtualizarArte, 250); }
        });
        dlg.addEventListener('click', function (ev) { if (ev.target === dlg) dlg.close(); });
    });
