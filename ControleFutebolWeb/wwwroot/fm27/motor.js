// Worker de /creators/fm27: abre o Python (Pyodide), lê o save com o fmsave e devolve o HTML do
// painel. Tudo roda no navegador: o save não é enviado ao servidor.
// A política de segurança desta pasta libera WebAssembly e blob: só para este arquivo (Program.cs).

// O Pyodide usa importScripts quando existe; aqui os módulos vêm por import().
self.importScripts = () => { throw new Error('sem importScripts'); };

const TIPOS = { 'pyodide.asm.wasm': 'application/wasm', 'python_stdlib.zip': 'application/zip' };
let py = null;

const etapa = (texto, pct) => postMessage({ etapa: texto, pct });
const memoria = () => {
    try { postMessage({ linha: 'Memória usada: ' + Math.round(py._module.HEAPU8.length / 1048576) + ' MB' }); } catch { /* só informativo */ }
};
const modulo = bytes => import(URL.createObjectURL(new Blob([bytes], { type: 'text/javascript' })));

async function baixar(url) {
    const r = await fetch(url);
    if (!r.ok) throw new Error('RuntimeError: Não foi possível baixar uma parte da ferramenta. Confira a internet e tente de novo.');
    return r;
}

async function abrirPython(urls) {
    etapa('Baixando a ferramenta (só na primeira vez)…', 2);
    const pecas = {};
    await Promise.all(Object.entries(urls.pecas).map(async ([nome, url]) => {
        const r = await baixar(url);
        pecas[nome] = new Uint8Array(await new Response(r.body.pipeThrough(new DecompressionStream('gzip'))).arrayBuffer());
    }));
    const [leitor, modelo] = await Promise.all([urls.leitor, urls.painel].map(async u => (await baixar(u)).text()));

    etapa('Abrindo o Python dentro do navegador…', 6);
    // As partes do Pyodide já estão na memória: o que ele pediria à rede sai daqui.
    const rede = self.fetch.bind(self);
    self.fetch = (u, o) => {
        const nome = String((u && u.url) || u).split('/').pop();
        return TIPOS[nome] ? Promise.resolve(new Response(pecas[nome], { headers: { 'Content-Type': TIPOS[nome] } })) : rede(u, o);
    };
    const { loadPyodide } = await modulo(pecas['pyodide.mjs']);
    const novo = await loadPyodide({
        indexURL: 'https://local.invalid/',
        lockFileContents: new TextDecoder().decode(pecas['pyodide-lock.json']),
        createPyodideModule: (await modulo(pecas['pyodide.asm.mjs'])).default,
        stdout: l => postMessage({ linha: l }),
        stderr: l => postMessage({ linha: l }),
    });

    etapa('Abrindo o leitor de saves…', 9);
    novo.unpackArchive(pecas['fmsave.whl'], 'wheel');
    novo.FS.mkdirTree('/app');
    novo.FS.writeFile('/app/construire.py', leitor);
    novo.FS.writeFile('/app/modele.html', modelo);
    // O jogo apaga as partidas mais antigas: as já lidas ficam guardadas no navegador para a próxima leitura.
    try {
        novo.FS.mkdirTree('/app/stock');
        novo.FS.mount(novo.FS.filesystems.IDBFS, {}, '/app/stock');
        await new Promise(ok => novo.FS.syncfs(true, ok));
    } catch { postMessage({ linha: 'O histórico de partidas não pôde ser guardado neste navegador.' }); }
    py = novo;
}

// O nome do erro vai junto: é por ele que a página reconhece o save regravado no meio da leitura.
const textoDe = e => {
    const texto = String((e && e.message) || e);
    return e && e.name === 'NotReadableError' ? 'NotReadableError: ' + texto : texto;
};
// Quando a leitura do arquivo falha dentro do Python, a chamada nunca responde e o erro só aparece aqui.
addEventListener('unhandledrejection', e => {
    e.preventDefault();
    postMessage({ erro: textoDe(e.reason), travou: true });
});

onmessage = async ({ data }) => {
    try {
        if (!py) await abrirPython(data.urls);
        py.FS.writeFile('/app/escudos.json', JSON.stringify(data.escudos || {}));
        py.FS.mkdirTree('/save');
        try { py.FS.unmount('/save'); } catch { /* primeira leitura */ }
        py.FS.mount(py.FS.filesystems.WORKERFS, { blobs: [{ name: 'partie.fm', data: data.arquivo }] }, '/save');
        etapa('Lendo o save…', 12);
        await py.runPythonAsync(`
import sys, runpy
sys.argv = ['construire.py', '--save', '/save/partie.fm', '--travail', '/travail', '--sortie', '/app/tableau.html', '--escudos', '/app/escudos.json', '--sans-anciennes']
try:
    runpy.run_path('/app/construire.py', run_name='__main__')
except SystemExit as e:
    if e.code not in (None, 0): raise RuntimeError(str(e.code))
`);
        memoria();
        try { await new Promise(ok => py.FS.syncfs(false, ok)); } catch { /* sem histórico guardado */ }
        postMessage({ html: py.FS.readFile('/app/tableau.html', { encoding: 'utf8' }) });
    } catch (e) {
        memoria();
        postMessage({ erro: textoDe(e) });
    }
};
