// Tela /Infos: filtros que aplicam ao clicar, favoritos e nova observação.
(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const token = () => document.querySelector('meta[name="csrf-token"]').content;

    function postar(url, dados) {
        return fetch(url, {
            method: 'POST',
            headers: { 'RequestVerificationToken': token(), 'X-Requested-With': 'XMLHttpRequest' },
            body: dados
        }).then(r => {
            // Sessão vencida: o login responde 200 com a página dele, não é sucesso.
            if (r.status !== 204) throw new Error('HTTP ' + r.status);
        });
    }

    // ── Filtros ──────────────────────────────────────────────
    const filtros = $('inf-filtros');

    function aplicar() {
        const dados = new FormData(filtros);
        // Todos os tipos marcados é o mesmo que nenhum filtro: deixa a URL curta.
        if (dados.getAll('tipos').length === filtros.querySelectorAll('[name=tipos]').length) dados.delete('tipos');
        if (!dados.get('regiao')) dados.delete('regiao');
        location.href = location.pathname + '?' + new URLSearchParams(dados);
    }

    filtros.addEventListener('submit', e => { e.preventDefault(); aplicar(); });
    filtros.addEventListener('change', e => {
        const campo = e.target.dataset.adiciona;
        if (campo) {
            if (!e.target.value) return;
            const novo = document.createElement('input');
            novo.type = 'hidden';
            novo.name = campo;
            novo.value = e.target.value;
            filtros.appendChild(novo);
        } else if (!e.target.name) return; // campo de busca dos combos
        aplicar();
    });
    $('inf-ordem').addEventListener('change', e => {
        filtros.elements.ordem.value = e.target.value;
        aplicar();
    });
    // A ordem continua na URL: sem nada nela, a tela voltaria ao último filtro usado.
    $('inf-limpar').addEventListener('click', () => {
        location.href = location.pathname + '?ordem=' + filtros.elements.ordem.value;
    });

    // ── Grade ou uma linha ───────────────────────────────────
    const times = $('inf-times');

    function mostrarModo(modo) {
        if (times) times.classList.toggle('linha', modo === 'linha');
        document.querySelectorAll('[data-modo]').forEach(b => b.setAttribute('aria-pressed', b.dataset.modo === modo));
        marcarCortados();
    }

    // "Ler tudo" só onde o texto foi mesmo cortado.
    function marcarCortados() {
        document.querySelectorAll('.inf-mais[aria-expanded=false]').forEach(b => {
            const texto = b.previousElementSibling;
            b.hidden = texto.scrollHeight <= texto.clientHeight + 1;
        });
    }

    let modo = 'grade';
    try { modo = localStorage.getItem('infos-modo') || modo; } catch (e) { }
    mostrarModo(modo);
    if (document.fonts) document.fonts.ready.then(marcarCortados);
    window.addEventListener('resize', marcarCortados);

    document.addEventListener('click', e => {
        const b = e.target.closest('button');
        if (!b) return;

        if (b.dataset.modo) {
            try { localStorage.setItem('infos-modo', b.dataset.modo); } catch (err) { }
            mostrarModo(b.dataset.modo);
        } else if (b.classList.contains('inf-mais')) {
            const abrir = b.getAttribute('aria-expanded') === 'false';
            b.setAttribute('aria-expanded', abrir);
            b.textContent = abrir ? 'Ler menos' : 'Ler tudo';
            b.previousElementSibling.classList.toggle('aberto', abrir);
        } else if (b.dataset.favorito) {
            const dados = new FormData();
            dados.append('timeId', b.dataset.favorito);
            dados.append('marcar', b.getAttribute('aria-pressed') !== 'true');
            b.disabled = true;
            postar('/Infos/Favorito', dados).then(() => location.reload()).catch(() => {
                b.disabled = false;
                alert('Não foi possível salvar o favorito. Recarregue a página e tente de novo.');
            });
        } else if ('nova' in b.dataset) {
            abrirPainel(b.dataset.nova);
        }
    });

    // ── Nova observação ──────────────────────────────────────
    const painel = $('inf-painel'), form = $('inf-form'), msg = $('inf-msg');
    const time = $('inf-time'), titulo = $('inf-titulo'), conteudo = $('inf-conteudo');
    let elenco = [], salvou = false;

    window.MencaoJogador.ativar(titulo, () => elenco);
    window.MencaoJogador.ativar(conteudo, () => elenco);

    time.addEventListener('change', () => {
        const id = time.value;
        elenco = [];
        if (!id) return;
        fetch('/AnotacoesTime/Elenco?timeId=' + id)
            .then(r => r.ok ? r.json() : [])
            .then(lista => { if (time.value === id) elenco = lista; })
            .catch(() => { });
    });

    function abrirPainel(timeId) {
        time.value = timeId;
        time.dispatchEvent(new Event('change', { bubbles: true }));
        avisar('');
        bootstrap.Offcanvas.getOrCreateInstance(painel).show();
    }

    function avisar(texto, erro) {
        msg.textContent = texto;
        msg.classList.toggle('erro', !!erro);
    }

    painel.addEventListener('shown.bs.offcanvas', () => { if (time.value) titulo.focus(); });
    // A lista só é refeita ao fechar, para dar para incluir várias em seguida.
    painel.addEventListener('hidden.bs.offcanvas', () => { if (salvou) location.reload(); });

    form.addEventListener('submit', e => {
        e.preventDefault();
        if (!time.value || !titulo.value.trim() || !conteudo.value.trim()) {
            avisar('Preencha o time, o título e o conteúdo.', true);
            return;
        }
        const outra = e.submitter && 'outra' in e.submitter.dataset;
        const botoes = form.querySelectorAll('[type=submit]');
        botoes.forEach(b => b.disabled = true);
        postar('/AnotacoesTime/Nova', new FormData(form)).then(() => {
            salvou = true;
            titulo.value = conteudo.value = $('inf-categoria').value = '';
            if (outra) {
                avisar('Salva em ' + time.options[time.selectedIndex].textContent.trim() + '.');
                titulo.focus();
            } else bootstrap.Offcanvas.getInstance(painel).hide();
        }).catch(() => avisar('Não foi possível salvar. O texto continua aqui: tente de novo.', true))
            .finally(() => botoes.forEach(b => b.disabled = false));
    });
})();
