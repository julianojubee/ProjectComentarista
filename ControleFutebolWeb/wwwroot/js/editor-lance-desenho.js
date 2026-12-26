// Editor de lance (/EditorLance): desenho das marcações e enquadramento.
//
// O mesmo código desenha na tela e no MP4 exportado; é isso que garante que o
// arquivo sai igual ao que o usuário viu.
//
// As coordenadas das marcações são frações do quadro do VÍDEO (0 a 1), nunca
// pixels: a mesma marcação serve para a tela, para 16:9 e para 9:16.
(function () {
    'use strict';

    var PI2 = Math.PI * 2;

    // Onde o quadro do vídeo cai dentro de uma saída W×H. "preencher" cobre a
    // saída toda e corta a sobra na posição pedida (0 = esquerda, 1 = direita);
    // "inteiro" mostra o quadro completo, com faixas.
    function enquadrar(vidW, vidH, W, H, modo, posicao) {
        var escala = modo === 'preencher' ? Math.max(W / vidW, H / vidH) : Math.min(W / vidW, H / vidH);
        var w = vidW * escala, h = vidH * escala;
        var px = modo === 'preencher' ? posicao : 0.5;
        return { x: (W - w) * px, y: (H - h) / 2, w: w, h: h };
    }

    function rgba(hex, a) {
        var n = parseInt(hex.slice(1), 16);
        return 'rgba(' + (n >> 16) + ',' + ((n >> 8) & 255) + ',' + (n & 255) + ',' + a + ')';
    }

    // Eixo maior da elipse vai de p[0] a p[1]; "larg" é a proporção do menor.
    function geometriaElipse(m, r) {
        var x1 = r.x + m.p[0][0] * r.w, y1 = r.y + m.p[0][1] * r.h;
        var x2 = r.x + m.p[1][0] * r.w, y2 = r.y + m.p[1][1] * r.h;
        var a = Math.hypot(x2 - x1, y2 - y1) / 2;
        return { cx: (x1 + x2) / 2, cy: (y1 + y2) / 2, a: a, b: a * m.larg, ang: Math.atan2(y2 - y1, x2 - x1) };
    }

    function desenharMarca(ctx, r, m, alfa) {
        var u = r.h / 1080;                 // 1 unidade = 1 px num quadro de 1080
        var pts = m.p.map(function (p) { return [r.x + p[0] * r.w, r.y + p[1] * r.h]; });
        var cor = m.cor || '#ffffff';
        var a = pts[0], b = pts[1];

        ctx.save();
        ctx.beginPath();
        ctx.rect(r.x, r.y, r.w, r.h);
        ctx.clip();
        ctx.globalAlpha = alfa == null ? 1 : alfa;
        ctx.lineWidth = 5 * u;
        ctx.lineCap = 'round';
        ctx.lineJoin = 'round';
        ctx.strokeStyle = cor;
        ctx.fillStyle = cor;
        // Sombra curta: sem ela o branco some em camisa clara e em linha do campo.
        ctx.shadowColor = 'rgba(0,0,0,.55)';
        ctx.shadowBlur = 6 * u;
        if (m.tracejado) ctx.setLineDash([12 * u, 13 * u]);

        if (m.tipo === 'coluna') {
            var l = m.larg * r.h / 2, ry = l * 0.32;
            var g = ctx.createLinearGradient(0, r.y, 0, a[1]);
            g.addColorStop(0, rgba(cor, 0.08));
            g.addColorStop(1, rgba(cor, 0.5));
            ctx.shadowBlur = 0;
            ctx.fillStyle = g;
            ctx.beginPath();
            ctx.moveTo(a[0] - l, r.y);
            ctx.lineTo(a[0] - l, a[1]);
            ctx.ellipse(a[0], a[1], l, ry, 0, Math.PI, 0, true);
            ctx.lineTo(a[0] + l, r.y);
            ctx.closePath();
            ctx.fill();
            ctx.setLineDash([]);
            ctx.lineWidth = 3.5 * u;
            ctx.beginPath();
            ctx.ellipse(a[0], a[1], l, ry, 0, Math.PI, 0, true);
            ctx.stroke();
        } else if (m.tipo === 'anel') {
            var la = m.larg * r.h / 2;
            ctx.beginPath();
            ctx.ellipse(a[0], a[1], la, la * 0.4, 0, 0, PI2);
            ctx.save();
            ctx.shadowBlur = 0;
            ctx.fillStyle = rgba(cor, 0.22);
            ctx.fill();
            ctx.restore();
            ctx.stroke();
        } else if (m.tipo === 'linha') {
            ctx.beginPath();
            ctx.moveTo(a[0], a[1]);
            ctx.lineTo(b[0], b[1]);
            ctx.stroke();
        } else if (m.tipo === 'seta') {
            var ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
            var comp = Math.hypot(b[0] - a[0], b[1] - a[1]);
            var ponta = Math.min(26 * u, comp);
            var bx = b[0] - Math.cos(ang) * ponta, by = b[1] - Math.sin(ang) * ponta;
            ctx.beginPath();
            ctx.moveTo(a[0], a[1]);
            ctx.lineTo(bx, by);
            ctx.stroke();
            ctx.setLineDash([]);
            ctx.beginPath();
            ctx.moveTo(b[0], b[1]);
            ctx.lineTo(bx - Math.sin(ang) * ponta * 0.5, by + Math.cos(ang) * ponta * 0.5);
            ctx.lineTo(bx + Math.sin(ang) * ponta * 0.5, by - Math.cos(ang) * ponta * 0.5);
            ctx.closePath();
            ctx.fill();
        } else if (m.tipo === 'elipse') {
            var e = geometriaElipse(m, r);
            ctx.beginPath();
            ctx.ellipse(e.cx, e.cy, e.a, e.b, e.ang, 0, PI2);
            ctx.save();
            ctx.shadowBlur = 0;
            ctx.fillStyle = rgba(cor, 0.14);
            ctx.fill();
            ctx.restore();
            ctx.stroke();
        } else if (m.tipo === 'area') {
            ctx.beginPath();
            pts.forEach(function (p, i) { if (i) ctx.lineTo(p[0], p[1]); else ctx.moveTo(p[0], p[1]); });
            if (!m.aberta) {
                ctx.closePath();
                ctx.save();
                ctx.shadowBlur = 0;
                ctx.fillStyle = rgba(cor, 0.14);
                ctx.fill();
                ctx.restore();
            }
            ctx.stroke();
        } else if (m.tipo === 'nome') {
            var c = caixaNome(ctx, r, m);
            ctx.setLineDash([]);
            ctx.fillStyle = 'rgba(12,16,20,.86)';
            ctx.beginPath();
            ctx.roundRect(c.x, c.y, c.w, c.h, 8 * u);
            ctx.fill();
            ctx.shadowBlur = 0;
            ctx.fillStyle = cor;
            ctx.textAlign = 'center';
            ctx.textBaseline = 'middle';
            ctx.fillText(m.texto, c.x + c.w / 2, c.y + c.h / 2 + 2 * u);
        }
        ctx.restore();
    }

    // Caixa do nome, centrada no ponto. Também ajusta a fonte do ctx, que o
    // desenho usa em seguida.
    function caixaNome(ctx, r, m) {
        var u = r.h / 1080;
        ctx.font = '700 ' + (34 * u) + 'px "Segoe UI", Roboto, Arial, sans-serif';
        var w = ctx.measureText(m.texto).width + 32 * u, h = 54 * u;
        return { x: r.x + m.p[0][0] * r.w - w / 2, y: r.y + m.p[0][1] * r.h - h / 2, w: w, h: h };
    }

    // Entrada e saída suaves dentro do congelamento.
    function alfaNaParada(decorrido, duracao) {
        return Math.max(0, Math.min(1, decorrido / 0.25, (duracao - decorrido) / 0.2));
    }

    window.LanceDesenho = {
        enquadrar: enquadrar,
        geometriaElipse: geometriaElipse,
        desenharMarca: desenharMarca,
        caixaNome: caixaNome,
        alfaNaParada: alfaNaParada
    };
})();
