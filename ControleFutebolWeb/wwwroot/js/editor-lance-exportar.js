// Editor de lance (/EditorLance): gera o MP4 no navegador.
//
// O vídeo nunca sobe para o servidor: a Mediabunny lê o arquivo do disco,
// decodifica quadro a quadro, o canvas recebe quadro + marcações e o resultado
// é codificado em H.264 + AAC, o par que Instagram, TikTok e X aceitam.
//
// Não é gravação de tela: cada quadro é pedido pelo tempo, então máquina lenta
// só demora mais, sem engasgar o vídeo.
(function () {
    'use strict';

    var FPS = 30;
    var TAXA_AUDIO = 48000;
    var FADE = 0.008;          // corte seco no som estala; 8 ms resolvem

    var biblioteca = null;
    function carregar() {
        if (!biblioteca) {
            biblioteca = import('/lib/mediabunny/mediabunny-1.66.8.min.js').catch(function (e) {
                biblioteca = null;   // rede caiu: a próxima tentativa recarrega
                throw e;
            });
        }
        return biblioteca;
    }

    function erro(msg) { var e = new Error(msg); e.amigavel = true; return e; }

    function abrir(MB, arquivo) {
        return new MB.Input({ source: new MB.BlobSource(arquivo), formats: MB.ALL_FORMATS });
    }

    // Transforma corte + congelamentos em trechos na ordem da saída. Cada parada
    // traz "t" (meio do quadro congelado, o que se mostra) e "corte" (começo desse
    // quadro, onde o trecho anterior termina e o seguinte recomeça). Cortar no meio
    // do quadro deixaria a leitura na divisa entre dois, repetindo ou pulando um.
    function montarTrechos(inicio, fim, paradas) {
        var trechos = [], fonte = inicio, saida = 0;
        paradas.filter(function (p) { return p.t >= inicio && p.t < fim; })
            .sort(function (a, b) { return a.t - b.t; })
            .forEach(function (p) {
                var corte = Math.max(fonte, p.corte);
                trechos.push({ de: fonte, ate: corte, saida: saida, dur: corte - fonte });
                saida += corte - fonte;
                trechos.push({ parada: p, de: p.t, saida: saida, dur: p.dur });
                saida += p.dur;
                fonte = corte;
            });
        trechos.push({ de: fonte, ate: fim, saida: saida, dur: fim - fonte });
        return { lista: trechos, total: saida + fim - fonte };
    }

    // Quadros por segundo do arquivo; o editor usa para andar quadro a quadro.
    async function lerFps(arquivo) {
        var MB = await carregar();
        var input = abrir(MB, arquivo);
        try {
            var trilha = await input.getPrimaryVideoTrack();
            if (!trilha) return null;
            return (await trilha.computePacketStats(120)).averagePacketRate || null;
        } finally { input.dispose(); }
    }

    // Som de saída inteiro num AudioBuffer: trechos em movimento tocam o áudio
    // original e os congelamentos ficam em silêncio.
    async function montarAudio(MB, trilha, base, trechos, total, cancelado) {
        var sink = new MB.AudioBufferSink(trilha);
        var ctx = new OfflineAudioContext(2, Math.ceil(total * TAXA_AUDIO), TAXA_AUDIO);
        for (var trecho of trechos) {
            if (trecho.parada || trecho.dur < 0.02) continue;
            var junto = null;
            for await (var w of sink.buffers(base + trecho.de, base + trecho.ate)) {
                if (cancelado()) return null;
                var b = w.buffer;
                if (!junto) junto = ctx.createBuffer(b.numberOfChannels, Math.ceil(trecho.dur * b.sampleRate), b.sampleRate);
                var em = Math.round((w.timestamp - base - trecho.de) * b.sampleRate);
                var pular = Math.max(0, -em);
                var cabe = Math.min(b.length - pular, junto.length - Math.max(0, em));
                if (cabe <= 0) continue;
                for (var c = 0; c < junto.numberOfChannels; c++) {
                    var canal = b.getChannelData(Math.min(c, b.numberOfChannels - 1));
                    junto.copyToChannel(canal.subarray(pular, pular + cabe), c, Math.max(0, em));
                }
            }
            if (!junto) continue;
            var fonte = ctx.createBufferSource(), ganho = ctx.createGain();
            fonte.buffer = junto;
            ganho.gain.setValueAtTime(0, trecho.saida);
            ganho.gain.linearRampToValueAtTime(1, trecho.saida + FADE);
            ganho.gain.setValueAtTime(1, trecho.saida + trecho.dur - FADE);
            ganho.gain.linearRampToValueAtTime(0, trecho.saida + trecho.dur);
            fonte.connect(ganho).connect(ctx.destination);
            fonte.start(trecho.saida);
        }
        return ctx.startRendering();
    }

    function fatia(buffer, de, ate) {
        var n = ate - de;
        var parte = new AudioBuffer({ length: n, numberOfChannels: buffer.numberOfChannels, sampleRate: buffer.sampleRate });
        for (var c = 0; c < buffer.numberOfChannels; c++)
            parte.copyToChannel(buffer.getChannelData(c).subarray(de, ate), c);
        return parte;
    }

    // op: { arquivo, inicio, fim, paradas, largura, altura, modo, posicao, som,
    //       progresso(0..1), cancelado() } → Blob, ou null se cancelado.
    async function exportar(op) {
        if (typeof VideoEncoder === 'undefined')
            throw erro('Este navegador não consegue gerar o vídeo. Use o Chrome ou o Edge no computador.');

        var MB = await carregar();
        var W = op.largura, H = op.altura;
        var input = abrir(MB, op.arquivo), output = null, pronto = false;
        try {
            var video = await input.getPrimaryVideoTrack();
            if (!video) throw erro('O arquivo não tem imagem de vídeo.');
            if (!(await video.canDecode())) throw erro('O navegador não consegue ler o formato deste vídeo. Converta para MP4 (H.264).');

            var qualidade = { bitrate: 10000000 };
            if (!(await MB.canEncodeVideo('avc', { width: W, height: H, frameRate: FPS, bitrate: qualidade.bitrate })))
                throw erro('Este navegador não gera MP4 em H.264. Use o Chrome ou o Edge no computador.');

            // O <video> conta o tempo a partir do primeiro quadro; a Mediabunny
            // devolve o carimbo gravado no arquivo, que pode não começar em zero.
            var base = Math.max(0, await input.getFirstTimestamp());
            var plano = montarTrechos(op.inicio, op.fim, op.paradas);

            var som = null;
            if (op.som) {
                var audio = await input.getPrimaryAudioTrack();
                if (audio) {
                    if (!(await audio.canDecode()) || !(await MB.canEncodeAudio('aac', { numberOfChannels: 2, sampleRate: TAXA_AUDIO, bitrate: 160000 })))
                        throw erro('Este navegador não consegue gravar o som deste vídeo. Desmarque "Manter o som" ou use o Chrome ou o Edge.');
                    som = await montarAudio(MB, audio, base, plano.lista, plano.total, op.cancelado);
                }
                if (op.cancelado()) return null;
            }

            var canvas = document.createElement('canvas');
            canvas.width = W; canvas.height = H;
            var ctx = canvas.getContext('2d', { alpha: false });

            output = new MB.Output({ format: new MB.Mp4OutputFormat({ fastStart: 'in-memory' }), target: new MB.BufferTarget() });
            var fonteVideo = new MB.CanvasSource(canvas, { codec: 'avc', bitrate: qualidade.bitrate, keyFrameInterval: 2 });
            output.addVideoTrack(fonteVideo, { frameRate: FPS });
            var fonteAudio = null;
            if (som) {
                fonteAudio = new MB.AudioBufferSource({ codec: 'aac', bitrate: 160000 });
                output.addAudioTrack(fonteAudio);
            }
            await output.start();

            // Um item por quadro da saída. Dentro do congelamento o tempo da fonte
            // se repete, e a biblioteca devolve o mesmo quadro sem decodificar de novo.
            var quadros = [], k = 0, n = Math.max(1, Math.round(plano.total * FPS));
            for (var i = 0; i < n; i++) {
                var o = (i + 0.5) / FPS;    // meio do quadro: longe das bordas de arredondamento
                while (k < plano.lista.length - 1 && o >= plano.lista[k].saida + plano.lista[k].dur) k++;
                var tr = plano.lista[k];
                quadros.push({
                    t: tr.parada ? tr.de : Math.min(tr.de + (o - tr.saida), op.fim),
                    parada: tr.parada || null,
                    decorrido: o - tr.saida
                });
            }

            var ret = null, idx = 0, audioAte = 0;
            var sink = new MB.VideoSampleSink(video);
            for await (var amostra of sink.samplesAtTimestamps(quadros.map(function (q) { return base + q.t; }))) {
                if (op.cancelado()) { if (amostra) amostra.close(); return null; }
                var q = quadros[idx];
                if (amostra) {
                    if (!ret) ret = LanceDesenho.enquadrar(amostra.displayWidth, amostra.displayHeight, W, H, op.modo, op.posicao);
                    ctx.fillStyle = '#0b0f12';
                    ctx.fillRect(0, 0, W, H);
                    amostra.draw(ctx, ret.x, ret.y, ret.w, ret.h);
                    amostra.close();
                    if (q.parada) {
                        var alfa = LanceDesenho.alfaNaParada(q.decorrido, q.parada.dur);
                        q.parada.marcas.forEach(function (m) { LanceDesenho.desenharMarca(ctx, ret, m, alfa); });
                    }
                }
                await fonteVideo.add(idx / FPS, 1 / FPS);
                idx++;
                if (fonteAudio && (idx % FPS === 0 || idx === n)) {
                    var ate = idx === n ? som.length : Math.min(som.length, Math.round(idx / FPS * TAXA_AUDIO));
                    if (ate > audioAte) await fonteAudio.add(fatia(som, audioAte, ate));
                    audioAte = ate;
                }
                if (idx % 5 === 0) op.progresso(idx / n);
            }
            if (!ret) throw erro('Não foi possível ler nenhum quadro deste trecho.');

            await output.finalize();
            pronto = true;
            op.progresso(1);
            return new Blob([output.target.buffer], { type: 'video/mp4' });
        } finally {
            if (output && !pronto) { try { await output.cancel(); } catch (e) { /* já encerrado */ } }
            input.dispose();
        }
    }

    window.LanceExportar = { exportar: exportar, lerFps: lerFps, montarTrechos: montarTrechos };
})();
