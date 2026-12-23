// Tela /FutebolPeloMundo: desenha o mapa (caminhos SVG já projetados em
// data/mapa-mundi.json) e abre o popup do país por mouse, toque ou teclado.
(function () {
    const raiz = document.getElementById('fpm');
    const mapa = document.getElementById('fpm-mapa');
    const popup = document.getElementById('fpm-popup');
    const corpo = document.getElementById('fpm-corpo');
    const seletor = document.getElementById('fpm-ir');
    const dados = JSON.parse(document.getElementById('fpm-dados').textContent);
    const semMovimento = matchMedia('(prefers-reduced-motion: reduce)');
    const folha = matchMedia('(max-width: 700px)');
    const NS = 'http://www.w3.org/2000/svg';
    const PEQUENO = 6; // abaixo disso, em unidades do mapa, o país ganha um ponto

    let svg, vistas, limite, vista, regiao, quadro;
    const paises = new Map();  // código → { p, g, raios }
    const prontos = new Map(); // código → HTML do popup
    let aberto = null, fixo = false, timer = 0, pedido = null;

    const criar = (nome, attrs, pai) => {
        const el = document.createElementNS(NS, nome);
        for (const k in attrs) el.setAttribute(k, attrs[k]);
        if (pai) pai.appendChild(el);
        return el;
    };
    const plural = (n, um, varios) => `${n.toLocaleString('pt-BR')} ${n === 1 ? um : varios}`;

    // ── Desenho ────────────────────────────────────
    function desenhar(d) {
        vistas = d.vistas;
        limite = { l: d.largura, a: d.altura };
        svg = criar('svg', { role: 'group', 'aria-label': 'Mapa-múndi. Use as setas para andar entre os países e Enter para abrir.' });
        const camada = criar('g', {}, svg), pulsos = criar('g', {}, svg);

        // Os pequenos por último, para o vizinho grande não cobrir o ponto.
        for (const p of [...d.paises].sort((a, b) => b.t - a.t)) {
            const info = dados[p.c];
            const nivel = !info ? 0 : info.c > 0 ? 2 : 1;
            const g = criar('g', { class: `fpm-pais n${nivel}`, role: 'button', tabindex: '-1', 'aria-label': p.n, 'data-c': p.c }, camada);
            g.style.animationDelay = `${Math.round(p.x * 0.7)}ms`;
            if (p.d) criar('path', { d: p.d }, g);
            const raios = [];
            if (p.t < PEQUENO && info) {
                raios.push([criar('circle', { class: 'ponto', cx: p.x, cy: p.y }, g), 3.5]);
                raios.push([criar('circle', { class: 'alvo', cx: p.x, cy: p.y }, g), 10]);
            }
            if (nivel === 2) {
                const pulso = criar('circle', { class: 'fpm-pulso', cx: p.x, cy: p.y }, pulsos);
                pulso.style.animationDelay = `${1000 + Math.round(p.x * 2)}ms`;
                raios.push([pulso, 18]);
            }
            paises.set(p.c, { p, g, raios });
        }
        paises.get('br').g.setAttribute('tabindex', '0');

        for (const p of d.paises) seletor.add(new Option(p.n, p.c));

        mapa.classList.add('entrando');
        setTimeout(() => mapa.classList.remove('entrando'), 1400);
        mapa.prepend(svg);
        document.getElementById('fpm-espera').remove();
        irPara(folha.matches ? 'sul' : 'mundo', true);
    }

    // ── Enquadramento ──────────────────────────────
    // O retângulo pedido cresce até a proporção da caixa: 1 px vale o mesmo nos dois eixos.
    function ajustar([x, y, l, a]) {
        const razao = mapa.clientWidth / mapa.clientHeight;
        const L = Math.max(l, a * razao), A = L / razao;
        return [x - (L - l) / 2, y - (A - a) / 2, L, A];
    }
    function mostrar(v) {
        vista = v;
        svg.setAttribute('viewBox', v.map(n => n.toFixed(2)).join(' '));
        const px = v[2] / mapa.clientWidth;
        for (const { raios } of paises.values()) for (const [c, r] of raios) c.setAttribute('r', (r * px).toFixed(2));
        mapa.classList.toggle('perto', v[2] < limite.l * 0.95);
    }
    function mover(alvo, imediato) {
        cancelAnimationFrame(quadro);
        if (imediato || semMovimento.matches) return mostrar(alvo);
        const de = vista, t0 = performance.now();
        (function passo(t) {
            const k = Math.min(1, Math.max(0, (t - t0) / 550)), e = 1 - Math.pow(1 - k, 3);
            mostrar(de.map((n, i) => n + (alvo[i] - n) * e));
            if (k < 1) quadro = requestAnimationFrame(passo);
        })(t0);
    }
    function marcarVista(nome) {
        regiao = nome;
        raiz.querySelectorAll('[data-vista]').forEach(b => b.setAttribute('aria-pressed', b.dataset.vista === nome));
    }
    function irPara(nome, imediato) {
        marcarVista(nome);
        mover(ajustar(vistas[nome]), imediato);
    }
    function centrar(p, largura) {
        const razao = mapa.clientWidth / mapa.clientHeight;
        const l = Math.min(limite.l, largura), a = l / razao;
        marcarVista(null);
        mover([p.x - l / 2, p.y - a / 2, l, a]);
    }
    // Mantém o centro da tela dentro do mapa.
    const prender = ([x, y, l, a]) => [
        Math.min(limite.l - l / 2, Math.max(-l / 2, x)), Math.min(limite.a - a / 2, Math.max(-a / 2, y)), l, a];

    // ── Popup ──────────────────────────────────────
    function abrir(c, ponto, fixar) {
        clearTimeout(timer);
        fixo = fixar;
        if (aberto === c) return;
        fechar();
        fixo = fixar;
        aberto = c;
        const { p, g } = paises.get(c), info = dados[c];
        g.classList.add('aberto');

        document.getElementById('fpm-nome').textContent = p.n;
        document.getElementById('fpm-resumo').textContent = info
            ? [info.c && plural(info.c, 'competição', 'competições'), info.j && plural(info.j, 'jogador', 'jogadores')].filter(Boolean).join(', ')
            : '';
        const bandeira = document.getElementById('fpm-bandeira');
        bandeira.hidden = false;
        bandeira.onerror = () => { bandeira.hidden = true; };
        bandeira.src = `${raiz.dataset.imagem}?url=${encodeURIComponent(`https://flagcdn.com/h24/${c}.png`)}`;

        popup.hidden = false;
        if (prontos.has(c)) corpo.innerHTML = prontos.get(c);
        else { corpo.innerHTML = '<p class="fpm-vazio">Carregando…</p>'; carregar(c, ponto); }
        corpo.scrollTop = 0;
        posicionar(ponto);
        // No celular a folha ocupa a metade de baixo: sobe o mapa para o país não sumir atrás.
        if (folha.matches) mapa.scrollIntoView({ block: 'start', behavior: semMovimento.matches ? 'auto' : 'smooth' });
    }

    async function carregar(c, ponto) {
        const controle = pedido = new AbortController();
        let html;
        try {
            const r = await fetch(`${raiz.dataset.pais}/${c}`, { signal: controle.signal });
            if (!r.ok || r.redirected) throw new Error(r.status);
            html = await r.text();
            prontos.set(c, html);
        } catch (e) {
            if (controle.signal.aborted) return;
            html = '<p class="fpm-vazio">Não foi possível carregar este país. Feche e tente de novo.</p>';
        }
        if (aberto !== c) return;
        corpo.innerHTML = html;
        posicionar(ponto);
    }

    // Ao lado do ponto, do lado que tiver espaço. No celular o CSS prende embaixo.
    function posicionar(ponto) {
        if (folha.matches) return;
        const l = popup.offsetWidth, a = popup.offsetHeight, folga = 14;
        const x = ponto.x + folga + l > innerWidth - 8 ? ponto.x - folga - l : ponto.x + folga;
        popup.style.left = `${Math.max(8, x)}px`;
        popup.style.top = `${Math.max(8, Math.min(ponto.y - 40, innerHeight - a - 8))}px`;
    }

    function fechar() {
        clearTimeout(timer);
        if (pedido) pedido.abort();
        pedido = null;
        if (aberto) paises.get(aberto).g.classList.remove('aberto');
        aberto = sobre = null;
        fixo = false;
        popup.hidden = true;
    }
    const fecharJa = () => { clearTimeout(timer); timer = setTimeout(fechar, 260); };

    const pontoDo = c => {
        const { p } = paises.get(c), m = svg.getScreenCTM();
        return { x: p.x * m.a + m.e, y: p.y * m.d + m.f };
    };

    // ── Mouse e toque ──────────────────────────────
    const paisDe = e => e.target.closest?.('.fpm-pais')?.dataset.c;
    let arrasto = null, arrastou = false, sobre = null, dispensado = null;

    function ligar() {
        // pointermove, e não pointerover: quando o popup fecha, o navegador dispara um
        // "over" no país que estava embaixo dele, mesmo com o mouse parado.
        svg.addEventListener('pointermove', e => {
            if (e.pointerType !== 'mouse' || arrasto || fixo) return;
            const c = paisDe(e);
            if (c !== dispensado) dispensado = null;
            if (!c || c === dispensado || c === sobre) return;
            sobre = c;
            clearTimeout(timer);
            if (c === aberto) return;
            // A espera evita pedir ao servidor cada país que o mouse só atravessa.
            const ponto = { x: e.clientX, y: e.clientY };
            timer = setTimeout(() => abrir(c, ponto, false), aberto ? 200 : 110);
        });
        svg.addEventListener('pointerout', e => {
            if (e.pointerType !== 'mouse' || paisDe({ target: e.relatedTarget || svg })) return;
            sobre = null;
            if (!fixo) fecharJa();
        });
        popup.addEventListener('pointerenter', () => clearTimeout(timer));
        popup.addEventListener('pointerleave', e => { if (e.pointerType === 'mouse' && !fixo) fecharJa(); });

        svg.addEventListener('pointerdown', e => {
            arrastou = false;
            if (e.button === 0 && e.isPrimary && mapa.classList.contains('perto')) arrasto = { id: e.pointerId, x: e.clientX, y: e.clientY, v: vista };
        });
        svg.addEventListener('pointermove', e => {
            if (!arrasto || e.pointerId !== arrasto.id) return;
            const dx = e.clientX - arrasto.x, dy = e.clientY - arrasto.y;
            if (!arrastou) {
                if (Math.hypot(dx, dy) < 6) return;
                arrastou = true;
                cancelAnimationFrame(quadro);
                arrasto.v = vista;
                fechar();
                marcarVista(null);
                svg.setPointerCapture(e.pointerId);
                mapa.classList.add('arrastando');
            }
            const px = arrasto.v[2] / mapa.clientWidth;
            mostrar(prender([arrasto.v[0] - dx * px, arrasto.v[1] - dy * px, arrasto.v[2], arrasto.v[3]]));
        });
        const soltar = () => { arrasto = null; mapa.classList.remove('arrastando'); };
        svg.addEventListener('pointerup', soltar);
        svg.addEventListener('pointercancel', soltar);

        svg.addEventListener('click', e => {
            if (arrastou) return;
            const c = paisDe(e);
            if (c) abrir(c, { x: e.clientX, y: e.clientY }, true); else fechar();
        });

        // ── Teclado ────────────────────────────────
        svg.addEventListener('focusin', e => {
            const c = paisDe(e);
            if (c && e.target.matches(':focus-visible')) abrir(c, pontoDo(c), true);
        });
        svg.addEventListener('keydown', e => {
            const c = paisDe(e);
            if (!c) return;
            const seta = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];
            if (seta) { e.preventDefault(); focar(vizinho(c, seta)); }
            else if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); abrir(c, pontoDo(c), true); popup.focus(); }
        });
        document.addEventListener('keydown', e => {
            if (e.key !== 'Escape' || !aberto) return;
            const g = paises.get(aberto).g, dentro = popup.contains(document.activeElement);
            dispensado = aberto; // o mouse ainda em cima não reabre
            fechar();
            if (dentro) devolverFoco(g);
        });
        document.addEventListener('pointerdown', e => {
            if (aberto && !popup.contains(e.target) && !mapa.contains(e.target)) fechar();
        });

        document.getElementById('fpm-fechar').addEventListener('click', () => {
            const g = aberto && paises.get(aberto).g;
            fechar();
            if (g) devolverFoco(g);
        });
        raiz.querySelectorAll('[data-vista]').forEach(b => b.addEventListener('click', () => { fechar(); irPara(b.dataset.vista); }));
        raiz.querySelectorAll('[data-zoom]').forEach(b => b.addEventListener('click', () => {
            fechar();
            const razao = mapa.clientWidth / mapa.clientHeight;
            const l = Math.min(limite.l, Math.max(50, vista[2] * b.dataset.zoom));
            if (l >= limite.l) return irPara('mundo');
            const a = l / razao;
            marcarVista(null);
            mover(prender([vista[0] + (vista[2] - l) / 2, vista[1] + (vista[3] - a) / 2, l, a]));
        }));
        seletor.addEventListener('change', () => {
            const c = seletor.value;
            if (!c) return;
            const { p } = paises.get(c), r = mapa.getBoundingClientRect();
            seletor.value = '';
            centrar(p, Math.max(120, p.t * 2.6));
            abrir(c, { x: r.left + r.width / 2 + 30, y: r.top + r.height / 2 }, true);
        });
        // Rolar a página tira o país de baixo do popup.
        addEventListener('scroll', () => { if (!folha.matches) fechar(); }, { passive: true });
        let larguraAnterior = mapa.clientWidth;
        addEventListener('resize', () => {
            if (mapa.clientWidth === larguraAnterior) return; // barra do navegador no celular
            larguraAnterior = mapa.clientWidth;
            fechar();
            if (regiao) irPara(regiao, true); else mover(ajustar(vista), true);
        });
    }

    // O país mais perto na direção da seta; desvio lateral pesa mais que distância.
    function vizinho(c, [dx, dy]) {
        const o = paises.get(c).p;
        let melhor = c, menor = Infinity;
        for (const { p } of paises.values()) {
            const x = p.x - o.x, y = p.y - o.y, frente = x * dx + y * dy, lado = Math.abs(x * dy) + Math.abs(y * dx);
            const custo = frente + lado * 2;
            if (p.c !== c && frente > 0 && lado <= frente * 1.5 && custo < menor) { menor = custo; melhor = p.c; }
        }
        return melhor;
    }
    function focar(c) {
        const { p, g } = paises.get(c);
        svg.querySelector('[tabindex="0"]')?.setAttribute('tabindex', '-1');
        g.setAttribute('tabindex', '0');
        const [x, y, l, a] = vista;
        if (p.x < x || p.x > x + l || p.y < y || p.y > y + a) { marcarVista(null); mover(prender([p.x - l / 2, p.y - a / 2, l, a]), true); }
        g.focus({ preventScroll: true });
    }
    // Devolver o foco não pode reabrir o popup que acabou de fechar.
    function devolverFoco(g) {
        svg.querySelector('[tabindex="0"]')?.setAttribute('tabindex', '-1');
        g.setAttribute('tabindex', '0');
        g.focus({ preventScroll: true });
        fechar();
    }

    fetch(raiz.dataset.mapa)
        .then(r => { if (!r.ok) throw new Error(r.status); return r.json(); })
        .then(d => { desenhar(d); ligar(); })
        .catch(e => {
            console.error('Mapa não carregou', e);
            const espera = document.getElementById('fpm-espera');
            if (espera) espera.textContent = 'O mapa não carregou. Recarregue a página para tentar de novo.';
        });
})();
