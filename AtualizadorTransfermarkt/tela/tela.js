'use strict';
const SITE = 'https://analisedecraque.cloud';
const app = document.getElementById('app');
let ambiente = { local: false };
let ligas = null;
let relogio = null;      // consulta periódica da busca em andamento
let tela = 0;            // muda a cada troca de tela: descarta resposta atrasada
let andamento = '';      // o que está desenhado na tela de andamento

// ── Utilidades ─────────────────────────────────────────────────────────────
// Todo texto entra como texto, nunca como HTML: os nomes vêm de fora.
function el(tag, props = {}, ...filhos) {
    const e = document.createElement(tag);
    for (const [k, v] of Object.entries(props)) {
        if (v == null || v === false) continue;
        if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
        else if (k in e) e[k] = v;
        else e.setAttribute(k, v);
    }
    e.append(...filhos.flat().filter(f => f != null && f !== false));
    return e;
}
const num = n => n.toLocaleString('pt-BR');
const b = t => el('strong', {}, typeof t === 'number' ? num(t) : t);
const qtd = (n, um, varios) => `${num(n)} ${n === 1 ? um : varios}`;
const data = d => d ? d.slice(0, 10).split('-').reverse().join('/') : null;
const chave = s => (s || '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();

async function api(url, corpo) {
    let r;
    try {
        r = await fetch(url, corpo === undefined ? {} : {
            method: 'POST', body: typeof corpo === 'string' ? corpo : JSON.stringify(corpo),
            headers: { 'Content-Type': 'application/json', 'X-Atualizador': '1' }
        });
    } catch {
        throw new Error('O programa foi fechado. Abra o AtualizadorTransfermarkt de novo e recarregue esta página.');
    }
    const texto = await r.text();
    const json = texto ? JSON.parse(texto) : null;
    if (!r.ok) throw new Error(json?.erro || `O programa respondeu com erro ${r.status}. Veja a janela dele.`);
    return json;
}

function imagem(url, nome, escudo) {
    const caixa = el('span', { className: 'at-logo' + (escudo ? ' escudo' : '') });
    const sigla = () => caixa.replaceChildren((nome || '?').slice(0, 3).toUpperCase());
    if (!url) { sigla(); return caixa; }
    caixa.append(el('img', { referrerPolicy: 'no-referrer', src: endereco(url), alt: '', onerror: sigla }));
    return caixa;
}
const endereco = url => url.startsWith('/') ? SITE + url
    : url.includes('media.api-sports.io') ? `${SITE}/MediaProxy/Imagem?url=${encodeURIComponent(url)}` : url;

// Retrato com o mesmo corte das telas do site; o clique abre a imagem inteira.
function retrato(url, nome, origem) {
    const vazio = () => el('span', { className: 'at-retrato vazio' }, 'Sem foto');
    if (!url) return vazio();
    const a = el('a', { className: 'at-retrato', href: endereco(url), target: '_blank', rel: 'noopener noreferrer' },
        el('img', { referrerPolicy: 'no-referrer', loading: 'lazy', src: endereco(url), alt: `Foto de ${nome} no ${origem}`, onerror: () => a.replaceWith(vazio()) }));
    return a;
}

const aviso = (texto, tipo = 'erro') => el('div', { className: `at-aviso ${tipo}`, role: 'alert' }, texto);
function mostrarErro(e) {
    app.querySelector('.at-aviso.passageiro')?.remove();
    const a = aviso(e.message);
    a.classList.add('passageiro');
    (app.querySelector('.at-main') || app).prepend(a);
    a.scrollIntoView({ block: 'center' });
}

function cabecalho({ titulo, sub, logo, voltar, acoes = [] }) {
    return el('div', { className: 'at-cab' }, logo,
        el('div', { className: 'at-cab-txt' },
            voltar && el('a', { className: 'at-voltar', href: voltar.href }, voltar.texto),
            el('h1', {}, titulo), el('p', {}, sub)),
        ...acoes);
}

const campoBusca = (rotulo, aoDigitar) => el('input', {
    type: 'search', className: 'at-busca', placeholder: rotulo, 'aria-label': rotulo,
    oninput: e => aoDigitar(chave(e.target.value.trim()))
});

// ── 1. Ligas ───────────────────────────────────────────────────────────────
async function telaLigas(vez) {
    app.replaceChildren(cabecalho({ titulo: 'Escolha a liga', sub: 'Carregando as competições do site...' }));
    ligas = await api('/api/ligas');
    if (vez !== tela) return;

    const grade = el('div', { className: 'at-grid' });
    const desenhar = filtro => {
        const lista = ligas.filter(l => chave(`${l.nome} ${l.regiao}`).includes(filtro));
        grade.replaceChildren(...lista.map(l => el('a', { className: 'at-card', href: `#/liga/${l.id}` },
            imagem(l.logoUrl, l.nome),
            el('div', { className: 'at-card-info' },
                el('div', { className: 'at-card-nome' }, l.nome),
                el('div', { className: 'at-card-sub' }, `${l.regiao}, temporada ${l.temporada}`),
                el('div', { className: 'at-card-sub' }, b(l.times), ' times, ', b(l.comLink), ' com link')))));
        if (!lista.length) grade.replaceChildren(el('p', { className: 'at-vazio' }, 'Nenhuma liga com esse nome.'));
    };
    const campo = campoBusca('Buscar liga ou país', desenhar);
    app.replaceChildren(
        cabecalho({ titulo: 'Escolha a liga', sub: 'Depois você busca os contratos de todos os times ou só dos que escolher.' }),
        el('div', { className: 'at-filtros' }, campo),
        el('div', { className: 'at-main' }, grade));
    desenhar('');
    campo.focus();
}

// ── 2. Times da liga ───────────────────────────────────────────────────────
async function telaTimes(vez, id) {
    app.replaceChildren(cabecalho({ titulo: 'Times', sub: 'Carregando os times da liga...' }));
    ligas ??= await api('/api/ligas');
    const liga = ligas.find(l => l.id === id);
    const times = liga && await api(`/api/ligas/${id}/times`);
    if (vez !== tela) return;
    if (!liga) { location.hash = '#/'; return; }

    const marcados = new Set();
    const novo = el('input', { type: 'checkbox' });
    const recentes = times.filter(t => t.recente).length;
    const vencidos = times.filter(t => !t.recente);
    const limpar = el('button', { type: 'button', className: 'at-link', onclick: () => { marcados.clear(); desenhar(); } }, 'Limpar seleção');
    const marcar = el('button', { type: 'button', className: 'at-link', onclick: () => { times.forEach(t => marcados.add(t.id)); desenhar(); } }, 'Marcar todos');
    const botao = el('button', {
        type: 'button', className: 'at-btn',
        onclick: () => iniciar(marcados.size ? [...marcados] : vencidos.map(t => t.id), id, novo.checked, botao)
    });
    const grade = el('div', { className: 'at-grid' });
    let filtro = '';

    const rotular = () => {
        botao.textContent = marcados.size ? `Buscar ${qtd(marcados.size, 'time', 'times')}`
            : !vencidos.length ? 'Todos já atualizados'
            : recentes ? `Buscar ${qtd(vencidos.length, 'time desatualizado', 'times desatualizados')}` : `Buscar todos os ${times.length} times`;
        botao.disabled = !marcados.size && !vencidos.length;
        limpar.hidden = !marcados.size;
        marcar.hidden = marcados.size === times.length;
        salvas.listar(times.filter(t => marcados.has(t.id)));
    };
    const cartao = t => {
        const nome = el('div', { className: 'at-card-nome' }, t.nome);
        const sub = (...f) => el('div', { className: 'at-card-sub' }, ...f);
        return el('label', { className: 'at-card' + (t.temLink ? '' : ' sem-link') }, imagem(t.escudoUrl, t.nome, true),
            el('div', { className: 'at-card-info' }, nome,
                sub(b(t.comContrato), ` de ${qtd(t.jogadores, 'jogador', 'jogadores')} com contrato`),
                sub(t.atualizadoEm ? `Atualizado em ${new Date(t.atualizadoEm).toLocaleDateString('pt-BR')}` : 'Nunca atualizado'),
                !t.temLink && sub('Sem link: procurado na página da liga')),
            el('input', {
                type: 'checkbox', checked: marcados.has(t.id),
                onchange: e => { e.target.checked ? marcados.add(t.id) : marcados.delete(t.id); rotular(); }
            }));
    };
    const salvas = blocoSalvas(id);
    const desenhar = () => {
        const lista = times.filter(t => chave(t.nome).includes(filtro));
        grade.replaceChildren(...lista.map(cartao));
        if (!lista.length) grade.replaceChildren(el('p', { className: 'at-vazio' }, 'Nenhum time com esse nome.'));
        rotular();
    };

    const semLink = times.filter(t => !t.temLink).length;
    app.replaceChildren(
        cabecalho({
            titulo: liga.nome, logo: imagem(liga.logoUrl, liga.nome), voltar: { href: '#/', texto: 'Trocar de liga' }, acoes: [botao],
            sub: [`Temporada ${liga.temporada}, `, b(times.length), ' times', semLink ? `, ${semLink} sem link` : '', recentes ? `, ${qtd(recentes, 'atualizado', 'atualizados')} nos últimos 3 dias` : '', '. Marque os times que quer ou busque todos os que faltam.']
        }),
        el('div', { className: 'at-filtros' }, campoBusca('Buscar time', f => { filtro = f; desenhar(); }), marcar, limpar,
            el('label', { className: 'at-opcao' }, novo, el('span', {}, 'Baixar de novo',
                el('small', {}, 'Sem marcar, usa a página guardada nos últimos 3 dias, se houver.')))),
        el('div', { className: 'at-main' }, salvas.bloco, grade));
    desenhar();
}

// Páginas de elenco salvas pelo navegador: funcionam mesmo com as consultas bloqueadas.
function blocoSalvas(liga) {
    const links = el('ul', { className: 'at-links' });
    const resposta = el('div', { 'aria-live': 'polite' });
    const listar = marcados => links.replaceChildren(...(marcados.length
        ? marcados.map(t => el('li', {}, t.paginaElenco
            ? el('a', { className: 'at-link', href: t.paginaElenco, target: '_blank', rel: 'noopener noreferrer' }, `Abrir elenco: ${t.nome}`)
            : `${t.nome}: sem link. Abra o elenco detalhado dele no Transfermarkt e salve; o programa reconhece o time`))
        : [el('li', {}, 'Marque os times abaixo para ver os links.')]));

    const escolher = el('input', {
        type: 'file', accept: '.html,.htm', multiple: true, 'aria-label': 'Escolher páginas salvas',
        onchange: async () => {
            const arquivos = [...escolher.files];
            if (!arquivos.length) return;
            escolher.disabled = true;
            const achados = new Set(), problemas = [];
            for (const a of arquivos) {
                try {
                    const r = await api(`/api/paginas?liga=${liga}`, await a.text());
                    r.times.forEach(id => achados.add(id));
                } catch (e) { problemas.push(`${a.name}: ${e.message}.`); }
            }
            escolher.value = '';
            escolher.disabled = false;
            const ler = achados.size > 0 && el('button', { type: 'button', className: 'at-btn', onclick: () => iniciar([...achados], liga, false, ler) },
                `Conferir ${qtd(achados.size, 'time', 'times')}`);
            resposta.replaceChildren(...problemas.map(p => aviso(p)), ...(ler ? [ler] : []));
            if (ler && !problemas.length) ler.click();
        }
    });
    const bloco = el('details', { className: 'at-salvas' },
        el('summary', {}, 'Consulta bloqueada? Use páginas salvas do navegador'),
        el('ol', {},
            el('li', {}, 'Abra o elenco de cada time:', links),
            el('li', {}, 'Na página aberta, aperte Ctrl+S e salve como "Página da Web, somente HTML".'),
            el('li', {}, 'Escolha aqui os arquivos salvos: ', escolher)),
        resposta);
    return { bloco, listar };
}

async function iniciar(times, liga, novo, botao) {
    botao.disabled = true;
    try {
        await api('/api/busca', { times, liga, novo });
        location.hash = '#/busca';
    } catch (e) { botao.disabled = false; mostrarErro(e); }
}

// ── 3. Busca e conferência ─────────────────────────────────────────────────
async function telaBusca(vez) {
    const estado = await api('/api/busca');
    if (vez !== tela) return;
    if (estado.rodando) {
        telaAndamento(estado);
        relogio = setTimeout(() => telaBusca(vez).catch(mostrarErro), 1000);
    } else if (!estado.times.length && !estado.erro && !estado.parada) {
        app.replaceChildren(
            cabecalho({ titulo: 'Última busca', sub: 'Nenhuma busca feita desde que o programa abriu.' }),
            el('div', { className: 'at-main at-vazio' }, el('a', { className: 'at-link', href: '#/' }, 'Escolher uma liga')));
    } else telaConferencia(estado);
}

function telaAndamento(estado) {
    const feitos = estado.times.length;
    const agora = `${tela}|${feitos}|${estado.total}|${estado.timeAtual}`;
    if (agora === andamento) return;   // nada mudou: não tira o foco do botão
    andamento = agora;
    app.replaceChildren(
        cabecalho({
            titulo: 'Buscando no Transfermarkt',
            sub: [b(feitos), ` de ${qtd(estado.total, 'time', 'times')}`, estado.timeAtual ? `. Agora: ${estado.timeAtual}` : ''],
            acoes: [el('button', {
                type: 'button', className: 'at-btn sec',
                onclick: e => { e.target.disabled = true; api('/api/busca/parar', {}).catch(mostrarErro); }
            }, 'Parar busca')]
        }),
        el('div', { className: 'at-main' },
            el('div', { className: 'at-progresso', role: 'progressbar', 'aria-label': 'Times consultados', 'aria-valuemin': 0, 'aria-valuemax': estado.total, 'aria-valuenow': feitos },
                el('div', { style: `width:${estado.total ? feitos / estado.total * 100 : 0}%` })),
            ...[...estado.times].reverse().map(t => el('div', { className: 'at-time at-time-linha' }, resumoTime(t)))));
}

const soPeloNome = j => j.casadoPor === 'nome';

function resumoTime(t) {
    const conferir = t.jogadores.filter(soPeloNome).length;
    return [
        imagem(t.escudoUrl, t.nome, true),
        el('div', { className: 'at-card-info' },
            el('div', { className: 'at-card-nome' }, t.nome),
            el('div', { className: 'at-card-sub' }, t.falha
                ? t.falha[0].toUpperCase() + t.falha.slice(1)
                : `${t.jogadores.length} de ${t.jogadores.length + t.soNoTransfermarkt.length} jogadores encontrados no site, ${t.jogadores.filter(j => j.temMudanca).length} com dado novo${t.linkNovo ? `, link encontrado (${t.linkNovo.nome})` : ''}${t.paginaDe ? `. Página guardada em ${new Date(t.paginaDe).toLocaleDateString('pt-BR')}` : ''}`)),
        t.falha ? el('span', { className: 'at-selo erro' }, 'Não processado')
            : conferir ? el('span', { className: 'at-selo alerta' }, `${conferir} para conferir`)
            : el('span', { className: 'at-selo ok' }, 'Tudo certo')
    ];
}

function telaConferencia(estado) {
    const todos = estado.times.flatMap(t => t.jogadores);
    const fora = new Set(todos.filter(j => j.duplicado).map(j => j.id));
    const trocar = new Set(todos.filter(j => j.sugereFoto).map(j => j.id));
    const processados = estado.times.filter(t => !t.falha).length;
    const abertos = new Set();
    const texto = el('p', { 'aria-live': 'polite' });
    const pronto = el('div');
    const lista = el('div');
    const gerar = el('button', {
        type: 'button', className: 'at-btn',
        onclick: () => gerarScript('/api/script', { jogadores: todos.filter(j => !fora.has(j.id)).map(j => j.id), fotos: [...trocar] }, gerar, pronto)
    }, 'Gerar script');

    const contar = () => {
        const n = todos.length - fora.size;
        const fotos = [...trocar].filter(id => !fora.has(id)).length;
        texto.replaceChildren(b(n), n === 1 ? ' jogador vai para o script' : ' jogadores vão para o script',
            fotos ? `, ${qtd(fotos, 'com foto nova', 'com foto nova')}` : '',
            fora.size ? `, ${qtd(fora.size, 'desmarcado', 'desmarcados')}` : '');
        gerar.disabled = !n;
        pronto.replaceChildren();   // o script gerado antes já não corresponde à seleção
    };
    const linha = j => {
        const completa = [j.preencheNascimento && 'nascimento', j.preencheAltura && 'altura'].filter(Boolean).join(' e ');
        const tr = el('tr', {},
            el('td', {}, el('input', {
                type: 'checkbox', checked: !fora.has(j.id), 'aria-label': `Incluir ${j.nome} no script`,
                onchange: e => {
                    e.target.checked ? fora.delete(j.id) : fora.add(j.id);
                    tr.classList.toggle('fora', !e.target.checked);
                    contar();
                }
            })),
            el('td', {}, el('div', { className: 'at-pessoa' }, retrato(j.fotoSite, j.nome, 'site'), el('div', {}, j.nome, j.nomeCompleto && el('small', { className: 'neutro' }, `Nome completo: ${j.nomeCompleto}`),
                j.duplicado && el('small', {}, `Parece ser a mesma pessoa que ${j.duplicado}`),
                j.fotoNoSite === 'Generica' && el('small', { className: 'neutro' }, 'Foto genérica')))),
            el('td', {}, el('div', { className: 'at-pessoa' }, retrato(j.fotoTm, j.nomeTm, 'Transfermarkt'), el('div', {}, j.nomeTm,
                j.trocaFoto && el('label', { className: 'at-troca' }, el('input', {
                    type: 'checkbox', checked: trocar.has(j.id), 'aria-label': `Usar a foto do Transfermarkt em ${j.nome}`,
                    onchange: e => { e.target.checked ? trocar.add(j.id) : trocar.delete(j.id); contar(); }
                }), 'Usar esta foto')))),
            el('td', { className: 'data' }, data(j.contrato) || 'Não informado',
                j.contratoAntes && j.contratoAntes !== j.contrato && el('small', { className: 'neutro' }, `Antes: ${data(j.contratoAntes)}`),
                j.emprestadoPor && el('small', { className: 'neutro' }, `Emprestado por ${j.emprestadoPor}`)),
            el('td', { className: 'data' }, data(j.desde) || 'Não informado'),
            el('td', { className: 'data' }, j.valor || 'Não informado',
                j.valorAntes && j.valorAntes !== j.valor && el('small', { className: 'neutro' }, `Antes: ${j.valorAntes}`)),
            el('td', {}, { nome: 'Nome', nascimento: 'Nascimento' }[j.casadoPor] || 'Id do Transfermarkt',
                completa && el('small', { className: 'neutro' }, `Completa ${completa}`),
                j.posicao && el('small', { className: 'neutro' }, `Posição: ${j.posicao}`)));
        tr.classList.toggle('conferir', soPeloNome(j));
        tr.classList.toggle('fora', fora.has(j.id));
        return tr;
    };

    const filtros = {
        todos: ['Todos', () => true],
        conferir: ['Para conferir', soPeloNome],
        novos: ['Com dado novo', j => j.temMudanca],
        fotos: ['Sem foto de verdade', j => j.sugereFoto]
    };
    const colunas = ['Incluir', 'No site', 'No Transfermarkt', 'Contrato até', 'No clube desde', 'Valor de mercado', 'Encontrado por'];
    const blocoTime = (t, qual) => {
        const geral = qual === 'todos';
        if (t.falha) return geral && el('div', { className: 'at-time at-time-linha' }, resumoTime(t));
        const jogadores = t.jogadores.filter(filtros[qual][1]);
        if (!jogadores.length) return null;
        const bloco = el('details', { className: 'at-time', open: qual === 'conferir' || qual === 'fotos' || estado.times.length === 1 || abertos.has(t.id) },
            el('summary', {}, resumoTime(t)),
            el('div', { className: 'at-tabela' }, el('table', {},
                el('thead', {}, el('tr', {}, colunas.map(c => el('th', { scope: 'col' }, c)))),
                el('tbody', {}, jogadores.map(linha)))),
            t.linkNovo && el('p', { className: 'at-nota' }, 'Link encontrado: ',
                el('a', { className: 'at-link', href: t.linkNovo.url, target: '_blank', rel: 'noopener' }, t.linkNovo.nome),
                '. Vai junto no script para o cadastro do time.'),
            geral && t.soNoTransfermarkt.length > 0 && el('p', { className: 'at-nota' },
                `Sem cadastro correspondente no site: ${t.soNoTransfermarkt.join(', ')}.`),
            geral && t.soNoSite > 0 && el('p', { className: 'at-nota' },
                `${qtd(t.soNoSite, 'jogador do site não está', 'jogadores do site não estão')} no elenco do Transfermarkt. Nada muda para eles.`));
        if (geral) bloco.addEventListener('toggle', () => bloco.open ? abertos.add(t.id) : abertos.delete(t.id));
        return bloco;
    };
    const desenhar = qual => {
        abas.forEach(a => a.setAttribute('aria-pressed', a.dataset.filtro === qual));
        const blocos = estado.times.map(t => blocoTime(t, qual)).filter(Boolean);
        const sugeridas = qual === 'fotos' ? todos.filter(j => j.sugereFoto) : [];
        const marcarFotos = sim => { sugeridas.forEach(j => sim ? trocar.add(j.id) : trocar.delete(j.id)); contar(); desenhar(qual); };
        if (sugeridas.length) blocos.unshift(el('div', { className: 'at-acoes at-lote' },
            el('button', { type: 'button', className: 'at-link', onclick: () => marcarFotos(true) }, 'Usar todas as fotos'),
            el('button', { type: 'button', className: 'at-link', onclick: () => marcarFotos(false) }, 'Não usar nenhuma')));
        lista.replaceChildren(...(blocos.length ? blocos : [el('p', { className: 'at-vazio' }, 'Nenhum jogador aqui.')]));
    };
    const abas = Object.entries(filtros).map(([f, [rotulo, passa]]) => el('button', {
        type: 'button', className: 'at-aba', 'data-filtro': f, onclick: () => desenhar(f)
    }, `${rotulo} (${num(todos.filter(passa).length)})`));

    app.replaceChildren(
        cabecalho({
            titulo: 'Confira antes de gerar', voltar: { href: '#/', texto: 'Nova busca' },
            sub: [b(processados), ` de ${qtd(estado.total, 'time processado', 'times processados')}. Quem foi encontrado só pelo nome merece uma olhada.`]
        }),
        el('div', { className: 'at-filtros' }, abas),
        el('div', { className: 'at-main' },
            estado.erro && aviso(`A busca parou por um erro: ${estado.erro}`),
            estado.recusado && aviso(['O Transfermarkt recusou a consulta e a busca parou. Espere algumas horas antes de buscar de novo. O que já veio pode ser usado. ',
                estado.liga && el('a', { className: 'at-link', href: `#/liga/${estado.liga}` }, 'Usar páginas salvas do navegador')], 'alerta'),
            estado.parada && aviso('Você parou a busca. O que já veio pode ser usado.', 'alerta'),
            pronto, lista));
    if (todos.length) app.append(el('div', { className: 'at-barra' }, texto, gerar));
    contar();
    desenhar('todos');
}

// ── 4. Transferências ──────────────────────────────────────────────────────
async function telaTransferencias(vez, resultado) {
    // A leitura das ligas demora em produção: sem isto, o clique parece não ter efeito.
    if (!resultado) app.replaceChildren(cabecalho({ titulo: 'Transferências', sub: 'Carregando as ligas...' }));
    const estado = await api('/api/transferencias');
    if (vez !== tela) return;
    if (estado.rodando) {
        andamentoTransferencias(estado);
        relogio = setTimeout(() => telaTransferencias(vez, true).catch(mostrarErro), 1000);
    } else if (estado.lista?.length && resultado) conferirTransferencias(estado);
    else await ligasDeTransferencias(vez, estado);
}

async function ligasDeTransferencias(vez, estado) {
    ligas ??= await api('/api/ligas');
    if (vez !== tela) return;
    const novo = el('input', { type: 'checkbox' });
    const comPagina = ligas.filter(l => l.codigoTm);
    const pedir = async (liga, baixar) => {
        try {
            await api('/api/transferencias', { liga, novo: baixar });
            // Depois de uma busca parada ou com erro, a lista aparece neste mesmo endereço.
            location.hash === '#/transferencias/resultado' ? navegar() : location.hash = '#/transferencias/resultado';
        } catch (e) { mostrarErro(e); }
    };
    const cartao = l => el('button', { type: 'button', className: 'at-card', onclick: () => pedir(l.id, novo.checked) },
        imagem(l.logoUrl, l.nome),
        el('span', { className: 'at-card-info' },
            el('span', { className: 'at-card-nome' }, l.nome),
            el('span', { className: 'at-card-sub' }, `${l.regiao}, `, b(l.comLink), ` de ${qtd(l.times, 'time', 'times')} com link`)));

    const salva = el('select', { className: 'at-busca', 'aria-label': 'Liga da página salva' }, comPagina.map(l => el('option', { value: l.id }, l.nome)));
    const abrir = el('a', { className: 'at-link', target: '_blank', rel: 'noopener noreferrer' }, 'Abrir transferências da liga');
    const apontar = () => { abrir.href = `https://www.transfermarkt.com.br/-/transfers/wettbewerb/${comPagina.find(l => l.id === +salva.value)?.codigoTm}`; };
    salva.onchange = apontar;
    if (comPagina.length) apontar();
    const arquivo = el('input', {
        type: 'file', accept: '.html,.htm', 'aria-label': 'Escolher a página salva',
        onchange: async () => {
            const f = arquivo.files[0];
            if (!f) return;
            try { await api(`/api/transferencias/pagina?liga=${salva.value}`, await f.text()); await pedir(+salva.value, false); }
            catch (e) { mostrarErro(new Error(`${f.name}: ${e.message}.`)); }
            arquivo.value = '';
        }
    });

    app.replaceChildren(
        cabecalho({ titulo: 'Transferências', sub: 'Escolha a liga. O programa compara as entradas e saídas do Transfermarkt com o time de cada jogador no site.' }),
        el('div', { className: 'at-filtros' }, el('label', { className: 'at-opcao' }, novo, el('span', {}, 'Baixar de novo',
            el('small', {}, 'Sem marcar, usa a página da liga guardada há menos de um dia, se houver.')))),
        el('div', { className: 'at-main' },
            estado.erro && aviso(`A última busca não funcionou: ${estado.erro}.`),
            estado.parada && aviso('Você parou a busca.', 'alerta'),
            estado.lista?.length > 0 && el('p', {}, el('a', { className: 'at-link', href: '#/transferencias/resultado' }, `Voltar ao último resultado: ${estado.liga.nome}`)),
            el('details', { className: 'at-salvas' },
                el('summary', {}, 'Consulta bloqueada? Use a página salva do navegador'),
                el('ol', {},
                    el('li', {}, 'Liga: ', salva, ' ', abrir),
                    el('li', {}, 'Na página aberta, aperte Ctrl+S e salve como "Página da Web, somente HTML".'),
                    el('li', {}, 'Escolha aqui o arquivo salvo: ', arquivo)),
                el('p', {}, 'Os elencos que faltarem podem ser salvos do mesmo jeito, pela tela de times da liga.')),
            el('div', { className: 'at-grid' }, comPagina.map(cartao))));
}

function andamentoTransferencias(estado) {
    const agora = `t${tela}|${estado.feitos}|${estado.total}|${estado.atual}`;
    if (agora === andamento) return;
    andamento = agora;
    app.replaceChildren(
        cabecalho({
            titulo: `Transferências: ${estado.liga.nome}`,
            sub: estado.total ? [b(estado.feitos), ` de ${qtd(estado.total, 'elenco conferido', 'elencos conferidos')}`, estado.atual ? `. Agora: ${estado.atual}` : ''] : 'Lendo a página da liga...',
            acoes: [el('button', {
                type: 'button', className: 'at-btn sec',
                onclick: e => { e.target.disabled = true; api('/api/transferencias/parar', {}).catch(mostrarErro); }
            }, 'Parar busca')]
        }),
        el('div', { className: 'at-main' },
            el('div', { className: 'at-progresso', role: 'progressbar', 'aria-label': 'Elencos conferidos', 'aria-valuemin': 0, 'aria-valuemax': estado.total, 'aria-valuenow': estado.feitos },
                el('div', { style: `width:${estado.total ? estado.feitos / estado.total * 100 : 0}%` }))));
}

const SITUACOES = {
    Confirmada: ['Confirmadas', 'ok', 'No elenco novo'],
    Conferir: ['Para conferir', 'alerta', 'Conferir'],
    SemClube: ['Sem clube', 'alerta', 'Sem clube'],
    ClubeSemLigacao: ['Clube sem link', 'erro', 'Clube sem link'],
    JogadorNaoEncontrado: ['Não achados no site', 'erro', 'Não achado'],
    Indefinida: ['Indefinidas', 'erro', 'Indefinida'],
    JaNoClube: ['Já certas', 'ok', 'Já certa']
};
const EXPLICA = {
    Confirmada: 'O elenco do clube novo no Transfermarkt já tem o jogador. Vêm marcadas.',
    Conferir: 'A página da liga diz que mudou, mas nenhum elenco confirma. Marque só as que você souber que são certas.',
    SemClube: 'Saíram sem destino conhecido ou pararam de jogar. Nada muda no site, que exige um time.',
    ClubeSemLigacao: 'O clube novo não está no site ou está sem o link do Transfermarkt. Cadastre o link no time e busque de novo.',
    JogadorNaoEncontrado: 'Não deu para saber qual cadastro do site é. Nada muda.',
    Indefinida: 'Não deu para saber em que clube o jogador ficou. Nada muda.',
    JaNoClube: 'O site já está igual ao Transfermarkt.'
};

function conferirTransferencias(estado) {
    const de = s => estado.lista.filter(t => t.situacao === s);
    const marcados = new Set(de('Confirmada').map(t => t.idTm));
    const texto = el('p', { 'aria-live': 'polite' });
    const pronto = el('div');
    const lista = el('div');
    const gerar = el('button', {
        type: 'button', className: 'at-btn',
        onclick: () => gerarScript('/api/transferencias/script', { jogadores: [...marcados] }, gerar, pronto)
    }, 'Gerar script');
    const contar = () => {
        texto.replaceChildren(b(marcados.size), marcados.size === 1 ? ' jogador vai mudar de time' : ' jogadores vão mudar de time');
        gerar.disabled = !marcados.size;
        pronto.replaceChildren();
    };
    const time = (t, nome) => t ? el('div', { className: 'at-pessoa at-clube' }, imagem(t.escudoUrl, t.nome, true), el('div', {}, t.nome)) : nome || 'Não informado';
    const linha = t => {
        const nome = t.jogador?.nome || t.nomeTm;
        const tr = el('tr', {},
            el('td', {}, t.podeEntrar && el('input', {
                type: 'checkbox', checked: marcados.has(t.idTm), 'aria-label': `Incluir ${nome} no script`,
                onchange: e => {
                    e.target.checked ? marcados.add(t.idTm) : marcados.delete(t.idTm);
                    tr.classList.toggle('fora', !e.target.checked);
                    contar();
                }
            })),
            el('td', {}, el('div', { className: 'at-pessoa' }, t.jogador && retrato(t.jogador.fotoUrl, nome, 'site'), el('div', {}, nome,
                t.jogador && t.jogador.nome !== t.nomeTm && el('small', { className: 'neutro' }, `No Transfermarkt: ${t.nomeTm}`),
                t.porNascimento && el('small', {}, 'Achado pelo nascimento e pelo nome')))),
            el('td', {}, time(t.de)),
            el('td', {}, time(t.para, t.destino)),
            el('td', {}, t.movimentos.map(m => el('div', {}, `${m.de} → ${m.para}`, el('small', { className: 'neutro' }, tipo(m.tipo)))),
                t.observacao && el('small', {}, t.observacao[0].toUpperCase() + t.observacao.slice(1))),
            el('td', { className: 'data' }, data(t.contrato) || 'Não informado',
                t.emprestadoPor && el('small', { className: 'neutro' }, `Emprestado por ${t.emprestadoPor}`)),
            el('td', {}, el('span', { className: `at-selo ${SITUACOES[t.situacao][1]}` }, SITUACOES[t.situacao][2])));
        tr.classList.toggle('fora', t.podeEntrar && !marcados.has(t.idTm));
        return tr;
    };
    const colunas = ['Incluir', 'Jogador', 'Time no site', 'Vai para', 'Na página da liga', 'Contrato até', 'Situação'];
    const desenhar = qual => {
        abas.forEach(a => a.setAttribute('aria-pressed', a.dataset.filtro === qual));
        const linhas = de(qual);
        const todas = sim => { linhas.forEach(t => sim ? marcados.add(t.idTm) : marcados.delete(t.idTm)); contar(); desenhar(qual); };
        lista.replaceChildren(el('p', {}, EXPLICA[qual]),
            linhas.some(t => t.podeEntrar) ? el('div', { className: 'at-acoes at-lote' },
                el('button', { type: 'button', className: 'at-link', onclick: () => todas(true) }, 'Marcar todas'),
                el('button', { type: 'button', className: 'at-link', onclick: () => todas(false) }, 'Desmarcar todas')) : '',
            linhas.length ? el('div', { className: 'at-time at-tabela' }, el('table', {},
                el('thead', {}, el('tr', {}, colunas.map(c => el('th', { scope: 'col' }, c)))),
                el('tbody', {}, linhas.map(linha)))) : el('p', { className: 'at-vazio' }, 'Nenhum jogador aqui.'));
    };
    const abas = Object.entries(SITUACOES).map(([s, [rotulo]]) => el('button', {
        type: 'button', className: 'at-aba', 'data-filtro': s, onclick: () => desenhar(s)
    }, `${rotulo} (${num(de(s).length)})`));

    app.replaceChildren(
        cabecalho({
            titulo: `Transferências: ${estado.liga.nome}`, acoes: [el('a', { className: 'at-btn sec', href: '#/transferencias' }, 'Escolher outra liga')],
            sub: [b(estado.lista.length), ' jogadores com movimento na temporada',
                estado.paginaDe ? `. Página de ${new Date(estado.paginaDe).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })}` : '',
                estado.futuras ? `. ${qtd(estado.futuras, 'movimento marcado', 'movimentos marcados')} para depois de hoje ${estado.futuras === 1 ? 'ficou' : 'ficaram'} de fora` : '', '.']
        }),
        el('div', { className: 'at-filtros' }, abas),
        el('div', { className: 'at-main' },
            estado.recusado && aviso('O Transfermarkt recusou uma consulta. Espere algumas horas antes de buscar de novo. O que já veio pode ser usado.', 'alerta'),
            estado.faltaram > 0 && aviso(`${qtd(estado.faltaram, 'elenco não pôde ser conferido', 'elencos não puderam ser conferidos')}: quem chegou a ${estado.faltaram === 1 ? 'esse clube' : 'esses clubes'} não aparece como confirmado.`, 'alerta'),
            pronto, lista),
        el('div', { className: 'at-barra' }, texto, gerar));
    contar();
    desenhar(de('Confirmada').length ? 'Confirmada' : 'Conferir');
}
const tipo = t => t === '?' ? 'Valor não divulgado' : t === '-' || !t ? 'Sem valor' : t[0].toUpperCase() + t.slice(1);

function botaoCopiar(rotulo, texto, classe = 'at-link') {
    const botao = el('button', {
        type: 'button', className: classe,
        onclick: async () => {
            await navigator.clipboard.writeText(texto);
            botao.textContent = 'Copiado';
            setTimeout(() => { botao.textContent = rotulo; }, 2500);
        }
    }, rotulo);
    return botao;
}

const contagem = (jogadores, links, fotos) =>
    qtd(jogadores, 'jogador', 'jogadores') + (fotos ? ` (${num(fotos)} com foto nova)` : '') + (links ? ` e ${qtd(links, 'link de time', 'links de time')}` : '');

async function gerarScript(url, escolha, botao, destino) {
    botao.disabled = true;
    try {
        const r = await api(url, escolha);
        const onde = ambiente.local ? 'no banco de desenvolvimento' : 'em produção';
        const executar = r.podeExecutar && el('button', {
            type: 'button', className: 'at-btn',
            onclick: async () => {
                if (await confirmar(`Atualizar ${contagem(r.jogadores, r.links, r.fotos)}?`,
                    ambiente.local ? 'A mudança vai para o banco de desenvolvimento.' : 'A mudança aparece no site na hora. O programa salva antes um arquivo para desfazer.',
                    'Atualizar'))
                    if (await executarScript(r, executar, resultado) !== 'NadaGravado') pendente.remove();
            }
        }, `Executar ${onde}`);
        const pendente = el('p', {}, ambiente.local ? 'O banco ainda não mudou.' : 'O site ainda não mudou.');
        const resultado = el('div', { 'aria-live': 'polite' });
        destino.replaceChildren(el('section', { className: 'at-pronto' },
            el('h2', {}, `Script gerado com ${contagem(r.jogadores, r.links, r.fotos)}`),
            pendente,
            el('div', { className: 'at-acoes' }, executar, r.comando && botaoCopiar('Copiar comando do terminal', r.comando)),
            resultado,
            ambiente.local && el('p', {}, 'Script do banco de desenvolvimento: não rode em produção, os ids são diferentes.'),
            el('p', { className: 'at-arquivo' }, `Script: ${r.sql}`), el('p', { className: 'at-arquivo' }, `Relatório: ${r.csv}`)));
        destino.scrollIntoView({ block: 'center' });
    } catch (e) { mostrarErro(e); }
    botao.disabled = false;
}

async function executarScript(script, botao, destino) {
    const rotulo = botao.textContent;
    botao.disabled = true;
    botao.textContent = 'Atualizando...';
    destino.replaceChildren();
    let r;
    try { r = await api('/api/script/executar', { id: script.id }); }
    catch (e) {
        destino.replaceChildren(aviso(e.message));
        botao.disabled = false;
        botao.textContent = rotulo;
        return 'NadaGravado';
    }

    const detalhes = el('details', { className: 'at-saida' }, el('summary', {}, 'Ver resposta do banco'), el('pre', {}, r.saida || 'Sem resposta.'));
    if (r.situacao === 'Gravado') {
        ligas = null;   // os totais da lista de ligas mudaram
        const pulados = script.jogadores - r.jogadores;
        botao.textContent = `Executado às ${new Date(r.quando).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}`;
        destino.replaceChildren(
            aviso(`Pronto: ${contagem(r.jogadores, r.links)} ${r.jogadores + r.links === 1 ? 'atualizado' : 'atualizados'}.`
                + (pulados > 0 ? ` ${qtd(pulados, 'jogador foi pulado', 'jogadores foram pulados')} por mudança de time ou de id depois da busca.` : ''), 'ok'),
            el('p', { className: 'at-arquivo' }, `Para desfazer: ${r.desfazer} `, r.comandoDesfazer && botaoCopiar('Copiar comando para desfazer', r.comandoDesfazer)),
            detalhes);
        return r.situacao;
    }
    botao.disabled = false;
    botao.textContent = 'Tentar de novo';
    destino.replaceChildren(
        r.situacao === 'Incerto'
            ? aviso('A conexão caiu durante a atualização e não deu para confirmar se gravou. Confira um jogador no site. Executar de novo não duplica nada.', 'alerta')
            : aviso('Nada foi gravado. Veja a resposta abaixo.'),
        r.desfazer && el('p', { className: 'at-arquivo' }, `Se gravou, para desfazer: ${r.desfazer}`), detalhes);
    detalhes.open = true;
    return r.situacao;
}

function confirmar(titulo, texto, acao) {
    return new Promise(resolver => {
        const d = el('dialog', { className: 'at-dialogo', 'aria-labelledby': 'dialogo-titulo', onclose: () => { resolver(d.returnValue === 'sim'); d.remove(); } },
            el('form', { method: 'dialog' },
                el('h2', { id: 'dialogo-titulo' }, titulo), el('p', {}, texto),
                el('div', { className: 'at-acoes' },
                    el('button', { className: 'at-btn neutro', value: 'nao', autofocus: true }, 'Cancelar'),
                    el('button', { className: 'at-btn', value: 'sim' }, acao))));
        app.append(d);
        d.showModal();
    });
}

// ── Navegação e tema ───────────────────────────────────────────────────────
function navegar() {
    clearTimeout(relogio);
    const vez = ++tela;
    const liga = location.hash.match(/^#\/liga\/(\d+)$/);
    const naBusca = location.hash === '#/busca';
    const nasTransferencias = location.hash.startsWith('#/transferencias');
    const aba = naBusca ? 'busca' : nasTransferencias ? 'transferencias' : 'liga';
    document.querySelectorAll('[data-nav]').forEach(a => a.classList.toggle('active', a.dataset.nav === aba));
    const abrir = naBusca ? telaBusca(vez) : nasTransferencias ? telaTransferencias(vez, location.hash.endsWith('/resultado')) : liga ? telaTimes(vez, +liga[1]) : telaLigas(vez);
    abrir.catch(e => { if (vez === tela) mostrarErro(e); });
    scrollTo(0, 0);
}

const tema = document.getElementById('theme-toggle-btn');
const escuro = () => document.documentElement.getAttribute('data-theme') === 'dark';
const rotularTema = () => { tema.textContent = escuro() ? 'Tema claro' : 'Tema escuro'; };
tema.addEventListener('click', () => {
    const novo = escuro() ? 'light' : 'dark';
    localStorage.setItem('site-theme', novo);
    document.documentElement.setAttribute('data-theme', novo);
    document.documentElement.setAttribute('data-bs-theme', novo);
    rotularTema();
});
rotularTema();

api('/api/ambiente').then(a => {
    ambiente = a;
    const e = document.getElementById('ambiente');
    e.textContent = a.local ? 'Banco de desenvolvimento' : 'Banco de produção, só leitura';
    e.classList.toggle('dev', a.local);
}).catch(() => { }).finally(() => {
    addEventListener('hashchange', navegar);
    navegar();
});
