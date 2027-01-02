// /creators/fm27: recebe o save do Football Manager, manda ler no worker (fm27/motor.js) e mostra o
// painel. O painel nasce do conteúdo do save, que pode ter vindo de outra pessoa: por isso abre num
// iframe isolado (sandbox sem allow-same-origin), sem acesso à conta nem aos dados do site.
(function () {
    'use strict';
    const raiz = document.getElementById('fm27');
    if (!raiz) return;
    const $ = id => document.getElementById(id);
    const urls = JSON.parse(raiz.dataset.urls);

    // ── O que fica guardado no navegador: último painel, acesso ao arquivo do save e escudos ──
    const abrirBanco = () => new Promise((ok, falha) => {
        const q = indexedDB.open('analisedecraque-fm27', 1);
        q.onupgradeneeded = () => q.result.createObjectStore('k');
        q.onsuccess = () => ok(q.result);
        q.onerror = () => falha(q.error);
    });
    async function ler(chave) {
        try {
            const db = await abrirBanco();
            return await new Promise(ok => {
                const q = db.transaction('k').objectStore('k').get(chave);
                q.onsuccess = () => ok(q.result);
                q.onerror = () => ok(null);
            });
        } catch { return null; }
    }
    async function guardar(chave, valor) {
        try {
            const db = await abrirBanco();
            await new Promise(ok => {
                const t = db.transaction('k', 'readwrite');
                t.objectStore('k').put(valor, chave);
                t.oncomplete = t.onerror = t.onabort = ok;
            });
        } catch { /* sem espaço ou navegação privada: a ferramenta funciona igual */ }
    }

    // ── Telas ──
    let painel = null;      // { html, nome, quando, modificado }
    let arquivoAtual = null, leitura = 0;
    function mostrar(tela) {
        $('fm-inicio').hidden = tela === 'painel';
        $('fm-escolha').hidden = tela !== 'escolha';
        $('fm-leitura').hidden = tela !== 'leitura';
        $('fm-painel').hidden = tela !== 'painel';
        document.body.classList.toggle('fm-aberto', tela === 'painel');
        if (tela !== 'painel') $('fm-quadro').removeAttribute('srcdoc');
    }
    function avancar(texto, pct) {
        if (texto) $('fm-etapa').textContent = texto;
        if (pct == null) return;
        $('fm-barra').firstElementChild.style.width = pct + '%';
        $('fm-barra').setAttribute('aria-valuenow', Math.round(pct));
    }

    // ── Painel ──
    // Isolado, o iframe não tem localStorage. Este substituto guarda no site só as duas preferências do painel.
    const PREFERENCIA = /^(omscout-suivi|tableau-fm-postes-\w+)$/;
    function preferencias() {
        try { return JSON.parse(localStorage.getItem('fm27-preferencias') || '{}') || {}; } catch { return {}; }
    }
    addEventListener('message', e => {
        if (e.source !== $('fm-quadro').contentWindow || !e.data || !PREFERENCIA.test(e.data.chave)) return;
        const p = preferencias();
        p[e.data.chave] = String(e.data.valor).slice(0, 200000);
        try { localStorage.setItem('fm27-preferencias', JSON.stringify(p)); } catch { /* cheio */ }
    });
    function comPreferencias(html) {
        const dados = JSON.stringify(preferencias()).replace(/</g, '\\u003c');
        return html.replace('<head>', () => '<head><script>{const d=' + dados + ';Object.defineProperty(window,"localStorage",{value:{' +
            'getItem:k=>k in d?d[k]:null,setItem(k,v){d[k]=String(v);parent.postMessage({chave:k,valor:d[k]},"*")},removeItem(k){delete d[k]}}})}<\/script>');
    }
    function abrirPainel() {
        if (!painel) return;
        mostrar('painel');
        $('fm-quadro').srcdoc = comPreferencias(painel.html);
        $('fm-nome').textContent = painel.nome || 'Seu save';
        $('fm-mudou').hidden = true;
        scrollTo(0, 0);
        vigiar();
    }
    function salvarPagina() {
        if (!painel) return;
        const a = document.createElement('a');
        a.href = URL.createObjectURL(new Blob([painel.html], { type: 'text/html' }));
        a.download = 'analise-de-craque-fm27.html';
        a.click();
        setTimeout(() => URL.revokeObjectURL(a.href), 4000);
    }

    // Com o painel aberto, avisa quando o save é gravado de novo no jogo.
    let relogio = 0;
    async function vigiar() {
        clearInterval(relogio);
        const h = await ler('arquivo');
        if (!h || !h.queryPermission || !painel) return;
        const referencia = painel.modificado || painel.quando;
        let visto = 0;
        relogio = setInterval(async () => {
            try {
                if ($('fm-painel').hidden || await h.queryPermission({ mode: 'read' }) !== 'granted') return;
                const f = await h.getFile();
                // Duas leituras iguais: o jogo terminou de gravar.
                if (f.lastModified > referencia + 1000 && f.lastModified === visto) { clearInterval(relogio); $('fm-mudou').hidden = false; }
                visto = f.lastModified;
            } catch { /* arquivo movido ou apagado */ }
        }, 20000);
    }

    // ── Leitura do save ──
    let motor = null, inicio = 0;
    function falhar(texto) {
        $('fm-erro').hidden = false;
        $('fm-erro').textContent = texto;
        avancar('Leitura interrompida', null);
        $('fm-nota').hidden = true;
        $('fm-fim').hidden = false;
        $('fm-abrir').hidden = $('fm-guardar').hidden = true;
    }
    function textoDoErro(erro) {
        if (/NotReadableError/.test(erro)) return 'O save mudou ou foi movido durante a leitura: isso acontece quando o FM27 salva no meio. Espere o jogo terminar de salvar e leia de novo.';
        if (/NotAFmSaveError/.test(erro)) return 'Este arquivo não é um save do Football Manager. Escolha o arquivo .fm da sua carreira.';
        if (/MemoryError|out of memory/i.test(erro)) return 'Faltou memória para ler este save. Feche as outras abas e programas e tente de novo.';
        const resumo = erro.trim().split('\n').slice(-2).join(' ');
        if (/RuntimeError: /.test(resumo)) return resumo.replace(/^.*RuntimeError: /, '');
        const linhas = (erro.match(/construire\.py", line \d+/g) || []).map(x => x.replace(/\D+/, '')).join(' > ');
        return 'A leitura falhou: ' + resumo + (linhas ? ' [referência ' + linhas + ']' : '');
    }
    // O leitor informa o nome da tabela em inglês.
    const ETAPAS = {
        clubs: 'clubes', 'league-tables': 'classificações', stages: 'fases dos campeonatos', 'team-match-stats': 'números dos times',
        'player-match-stats': 'números dos jogadores', players: 'jogadores', 'player-season-stats': 'números da temporada',
        'player-season-history': 'temporadas anteriores', fixtures: 'calendário', competitions: 'competições', nations: 'países', tactics: 'táticas',
    };
    function aoReceber({ data }) {
        if (data.etapa) avancar(data.etapa, data.pct);
        if (data.linha) {
            const d = $('fm-diario');
            d.textContent += data.linha + '\n';
            d.scrollTop = d.scrollHeight;
            if (/lendo:/.test(data.linha)) avancar('Lendo o save: ' + (ETAPAS[data.linha.replace(/.*lendo:\s*/, '').split(' ')[0]] || 'dados do jogo') + '…', Math.min(92, 12 + ++leitura * 2.6));
            else if (/^Base de comparação/.test(data.linha)) avancar('Calculando percentis e notas…', 80);
            else if (/^Coletivo/.test(data.linha)) avancar('Montando as páginas…', 94);
        }
        if (data.html) {
            painel = { html: data.html, nome: arquivoAtual.name, quando: Date.now(), modificado: arquivoAtual.lastModified || 0 };
            guardar('painel', painel);
            const s = Math.round((Date.now() - inicio) / 1000);
            avancar('Seu painel está pronto (' + Math.floor(s / 60) + ' min ' + s % 60 + ' s)', 100);
            $('fm-fim').hidden = false;
            $('fm-nota').hidden = true;
            $('fm-abrir').hidden = $('fm-guardar').hidden = false;
            $('fm-abrir').focus();
        }
        if (data.erro) {
            // O Python não se recupera desta falha: a próxima leitura começa com um worker novo.
            if (motor && (data.travou || /NotReadableError/.test(data.erro))) { motor.terminate(); motor = null; }
            falhar(textoDoErro(data.erro));
        }
    }
    async function lerSave(arquivo, acesso) {
        if (!arquivo) return;
        if (!/\.fm$/i.test(arquivo.name || '')) { avisar('Este arquivo não termina em .fm: não é um save do Football Manager.'); return; }
        avisar('');
        arquivoAtual = arquivo;
        // Sem acesso durável (arquivo solto pela janela comum), o guardado seria de outro save.
        guardar('arquivo', acesso || null);
        mostrar('leitura');
        $('fm-fim').hidden = $('fm-erro').hidden = true;
        $('fm-nota').hidden = false;
        $('fm-diario').textContent = '';
        inicio = Date.now();
        leitura = 0;
        avancar('Preparando…', 1);
        if (!motor) {
            motor = new Worker(urls.motor);
            motor.onmessage = aoReceber;
            motor.onerror = () => { motor = null; falhar('A ferramenta não conseguiu iniciar neste navegador. Tente o Chrome ou o Edge em um computador.'); };
        }
        const e = await ler('escudos');
        motor.postMessage({ arquivo, urls, escudos: e && e.m });
    }
    const avisar = texto => { $('fm-aviso').textContent = texto; $('fm-aviso').hidden = !texto; };

    // ── Escudos: lê os config.xml da pasta (ex.: 630.png → graphics/pictures/club/630/logo) e reduz as imagens ──
    const PULA = /df11|regen|face|kits/i;
    async function* daPasta(pasta, caminho = '') {
        for await (const h of pasta.values()) {
            const nome = caminho + h.name;
            if (h.kind === 'directory') { if (!PULA.test(h.name)) yield* daPasta(h, nome + '/'); }
            else if (/\.(png|xml)$/i.test(h.name)) yield [nome, () => h.getFile()];
        }
    }
    function* daLista(lista) {
        for (const f of lista) if (/\.(png|xml)$/i.test(f.name) && !PULA.test(f.webkitRelativePath)) yield [f.webkitRelativePath || f.name, async () => f];
    }
    async function reduzir(img, lado) {
        const k = Math.min(1, lado / Math.max(img.width, img.height));
        const c = new OffscreenCanvas(Math.max(1, Math.round(img.width * k)), Math.max(1, Math.round(img.height * k)));
        const x = c.getContext('2d');
        x.imageSmoothingQuality = 'high';
        x.drawImage(img, 0, 0, c.width, c.height);
        const bytes = new Uint8Array(await (await c.convertToBlob({ type: 'image/webp', quality: .8 })).arrayBuffer());
        let t = '';
        for (const b of bytes) t += String.fromCharCode(b);
        return 'data:image/webp;base64,' + btoa(t);
    }
    async function lerEscudos(lista) {
        const texto = $('fm-escudos-texto');
        $('fm-escudos').disabled = $('fm-escolher').disabled = true;
        try {
            const arquivos = new Map(), configs = [];
            for await (const [caminho, abrir] of lista) {
                arquivos.set(caminho.toLowerCase(), abrir);
                if (/(^|\/)config\.xml$/i.test(caminho)) configs.push(caminho);
                if (arquivos.size % 500 === 0) texto.textContent = 'Procurando escudos… ' + arquivos.size + ' arquivos vistos';
            }
            const alvo = new Map();
            for (const c of configs) {
                const pasta = c.slice(0, c.lastIndexOf('/') + 1).toLowerCase();
                const xml = await (await arquivos.get(c.toLowerCase())()).text();
                for (const m of xml.matchAll(/from="([^"]+)"\s+to="graphics\/pictures\/(club|comp)\/(\d+)\/(?:logo|icon)"/g)) {
                    const abrir = arquivos.get(pasta + m[1].toLowerCase() + '.png');
                    if (!abrir) continue;
                    const chave = (m[2] === 'club' ? 'TCM1_' : 'TCM2_') + m[3], f = await abrir(), atual = alvo.get(chave);
                    if (!atual || f.size > atual.size) alvo.set(chave, f);
                }
            }
            for (const [caminho, abrir] of arquivos) {
                const m = caminho.match(/(?:^|\/)(tcm[12]_\d+)\.png$/);
                if (m) alvo.set(m[1].toUpperCase(), await abrir());
            }
            const prontos = {};
            let n = 0;
            for (const [chave, f] of alvo) {
                try {
                    const img = await createImageBitmap(f);
                    prontos[chave] = [await reduzir(img, 48), await reduzir(img, 104)];
                    img.close();
                } catch { /* imagem com defeito */ }
                if (++n % 50 === 0) texto.textContent = 'Preparando escudos… ' + n + ' de ' + alvo.size;
            }
            n = Object.keys(prontos).length;
            if (!n) { texto.textContent = 'Nenhum escudo encontrado nesta pasta. Escolha a pasta “logos”, dentro de “graphics”.'; return; }
            await guardar('escudos', { m: prontos, n });
            dizerEscudos(n);
        } catch (e) {
            texto.textContent = 'Não foi possível ler a pasta: ' + (e.message || e);
        } finally {
            $('fm-escudos').disabled = $('fm-escolher').disabled = false;
        }
    }
    function dizerEscudos(n) {
        $('fm-escudos-texto').textContent = n.toLocaleString('pt-BR') + ' escudos guardados neste navegador.';
        $('fm-escudos').textContent = 'Trocar pasta';
    }

    // ── Botões e arrastar ──
    // A janela que devolve acesso durável ao arquivo recusa a pasta de saves no Mac e no Linux: fora do Windows, vai a comum.
    const duravel = () => !!window.showOpenFilePicker && /^win/i.test((navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || '');
    $('fm-escolher').onclick = async () => {
        if (!duravel()) { $('fm-arquivo').click(); return; }
        let h;
        try { [h] = await showOpenFilePicker({ types: [{ description: 'Save do Football Manager', accept: { 'application/octet-stream': ['.fm'] } }] }); }
        catch (e) { if (e.name !== 'AbortError') $('fm-arquivo').click(); return; }
        lerSave(await h.getFile(), h);
    };
    $('fm-arquivo').onchange = e => { lerSave(e.target.files[0], null); e.target.value = ''; };
    $('fm-escudos').onclick = async () => {
        if (!window.showDirectoryPicker) { $('fm-pasta').click(); return; }
        let pasta;
        try { pasta = await showDirectoryPicker({ id: 'escudos' }); }
        catch (e) { if (e.name !== 'AbortError') $('fm-pasta').click(); return; }
        lerEscudos(daPasta(pasta));
    };
    $('fm-pasta').onchange = e => lerEscudos(daLista([...e.target.files]));

    const area = $('fm-area');
    for (const ev of ['dragenter', 'dragover']) area.addEventListener(ev, e => { e.preventDefault(); area.classList.add('sobre'); });
    for (const ev of ['dragleave', 'drop']) area.addEventListener(ev, e => { e.preventDefault(); area.classList.remove('sobre'); });
    area.addEventListener('drop', async e => {
        const arquivo = e.dataTransfer.files[0], item = e.dataTransfer.items && e.dataTransfer.items[0];
        let h = null;
        try { if (item && item.getAsFileSystemHandle) h = await item.getAsFileSystemHandle(); } catch { /* segue com o arquivo */ }
        if (h && h.kind === 'directory') lerEscudos(daPasta(h)); else lerSave(arquivo, h);
    });
    // Soltar fora da área faria o navegador baixar ou abrir o arquivo.
    addEventListener('dragover', e => e.preventDefault());
    addEventListener('drop', e => e.preventDefault());

    async function relerSave() {
        const h = await ler('arquivo');
        try {
            if (h && await h.requestPermission({ mode: 'read' }) === 'granted') { lerSave(await h.getFile(), h); return; }
        } catch { /* arquivo movido ou apagado */ }
        voltar();
        avisar('Solte o seu save aqui de novo: o navegador não guardou o acesso ao arquivo.');
    }
    function voltar() { clearInterval(relogio); mostrar('escolha'); dizerAnterior(); }
    async function dizerAnterior() {
        const h = await ler('arquivo');
        $('fm-anterior').hidden = !painel && !h;
        $('fm-reabrir').hidden = !painel;
        $('fm-reler').hidden = !h;
        if (painel) {
            const d = new Date(painel.quando);
            $('fm-anterior-texto').textContent = 'Último painel: ' + (painel.nome || 'save') + ', de ' + d.toLocaleDateString('pt-BR') + ' às ' + d.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' }) + '.';
        } else if (h) $('fm-anterior-texto').textContent = 'Último save: ' + h.name + '.';
    }
    $('fm-abrir').onclick = $('fm-reabrir').onclick = abrirPainel;
    $('fm-guardar').onclick = $('fm-baixar').onclick = salvarPagina;
    $('fm-outro').onclick = $('fm-trocar').onclick = voltar;
    $('fm-reler').onclick = $('fm-atualizar').onclick = $('fm-mudou').onclick = relerSave;
    // Fechar a aba no meio da leitura perde os minutos já gastos.
    addEventListener('beforeunload', e => { if (!$('fm-leitura').hidden && $('fm-fim').hidden) e.preventDefault(); });

    (async () => {
        const e = await ler('escudos');
        if (e && e.n) dizerEscudos(e.n);
        painel = await ler('painel') || null;
        dizerAnterior();
    })();
})();
