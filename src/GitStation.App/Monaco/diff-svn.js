import { WorkerBasedDiffProviderFactoryService } from './node_modules/monaco-editor/esm/vs/editor/browser/widget/diffEditor/diffProviderFactoryService.js';
import { StandaloneServices } from './node_modules/monaco-editor/esm/vs/editor/standalone/browser/standaloneServices.js';
import { IInstantiationService } from './node_modules/monaco-editor/esm/vs/platform/instantiation/common/instantiation.js';
import { IEditorWorkerService } from './node_modules/monaco-editor/esm/vs/editor/common/services/editorWorker.js';
import { LineRange } from './node_modules/monaco-editor/esm/vs/editor/common/core/ranges/lineRange.js';
import { DetailedLineRangeMapping } from './node_modules/monaco-editor/esm/vs/editor/common/diff/rangeMapping.js';

// O worker calcula um diff por vez e não sabe parar. O cálculo que ninguém mais espera tem este prazo, contado do começo
// dele, para terminar sozinho; depois o worker é encerrado, e o arquivo seguinte recomeça num novo.
const PRAZO_DO_CANCELADO = 500;

function ligarDetalhes() {
    const emCurso = new Set();

    // O Monaco não tem API para isto: estes são os campos em que ele guarda o worker, e sem worker ele cria outro.
    function reiniciarWorker() {
        const gerente = StandaloneServices.get(IEditorWorkerService)._workerManager;
        gerente._editorWorkerClient?.dispose();
        gerente._editorWorkerClient = null;
        for (const calculo of emCurso) calculo.comecar();
    }

    return (monaco, original, modificado, opcoes, token) => new Promise((resolver, rejeitar) => {
        const inicio = performance.now();
        let vez = 0;
        let prazo;
        const terminar = (sair, valor) => {
            vez++;
            clearTimeout(prazo);
            for (const inscricao of inscricoes) inscricao.dispose();
            emCurso.delete(calculo);
            sair(valor);
        };
        const calculo = {
            // O cálculo que estava no worker encerrado não responde mais; só a última vez vale.
            comecar() {
                const esta = ++vez;
                monaco.computeDiff(original, modificado, opcoes, token).then(
                    diff => { if (esta === vez) terminar(resolver, diff); },
                    erro => { if (esta === vez) terminar(rejeitar, erro); });
            },
        };
        const cancelar = () => {
            prazo ??= setTimeout(() => {
                terminar(resolver, { changes: [], identical: false, quitEarly: true, moves: [] });
                reiniciarWorker();
            }, Math.max(0, PRAZO_DO_CANCELADO - (performance.now() - inicio)));
        };
        // Trocar de arquivo não cancela o token (o Monaco 0.58 não solta o modelo anterior do diff), mas descarta os textos.
        const inscricoes = [token.onCancellationRequested(cancelar), original.onWillDispose(cancelar), modificado.onWillDispose(cancelar)];
        emCurso.add(calculo);
        calculo.comecar();
    });
}

function ligarDiffSvn(host) {
    const calcularDetalhes = ligarDetalhes();
    const cargas = new WeakMap();
    const respondidos = new WeakMap();
    const esperas = new Map();
    let numero = 0;

    function pedir(carga, antes, depois, ignorarEspacos, token) {
        if (token.isCancellationRequested) return Promise.resolve(null);
        const pedido = ++numero;
        return new Promise(resolver => {
            const terminar = blocos => {
                clearTimeout(prazo);
                cancelamento.dispose();
                esperas.delete(pedido);
                resolver(blocos);
            };
            const prazo = setTimeout(() => terminar(null), 10000);
            const cancelamento = token.onCancellationRequested(() => terminar(null));
            esperas.set(pedido, terminar);
            try { host.postMessage({ tipo: 'calcularDiffSvn', pedido, carga, antes, depois, ignorarEspacos }); }
            catch { terminar(null); }
        });
    }

    // Os blocos dependem só dos dois textos e da opção de espaços. Na mesma carga, voltar a opção, trocar de colunas (o
    // Monaco recalcula por causa dos movimentos) ou desfazer repete um pedido já respondido: a versão alternativa do modelo
    // volta ao mesmo número quando o desfazer restaura o texto. Outra carga tem modelos novos e pede de novo.
    function guardados(original, modificado, antes, depois, ignorarEspacos) {
        let porChave = respondidos.get(original);
        if (!porChave) respondidos.set(original, porChave = new Map());
        const chave = [modificado.id, original.getAlternativeVersionId(), modificado.getAlternativeVersionId(), antes.length, depois.length, ignorarEspacos].join(',');
        return {
            blocos: porChave.get(chave),
            guardar(blocos) {
                if (!blocos) return;
                porChave.delete(chave);
                porChave.set(chave, blocos);
                if (porChave.size > 8) porChave.delete(porChave.keys().next().value);
            },
        };
    }

    if (host) StandaloneServices.initialize({
        diffProviderFactoryService: {
            createDiffProvider(options) {
                const fabrica = StandaloneServices.get(IInstantiationService).createInstance(WorkerBasedDiffProviderFactoryService);
                const monaco = fabrica.createDiffProvider(options);
                return {
                    onDidChange: monaco.onDidChange,
                    dispose: () => monaco.dispose(),
                    async computeDiff(original, modificado, opcoes, token) {
                        const carga = cargas.get(original);
                        if (carga === undefined || original.isDisposed() || modificado.isDisposed())
                            return calcularDetalhes(monaco, original, modificado, opcoes, token);

                        const antes = original.getLinesContent();
                        const depois = modificado.getLinesContent();
                        const guardado = guardados(original, modificado, antes, depois, opcoes.ignoreTrimWhitespace);
                        const [blocos, detalhe] = await Promise.all([
                            guardado.blocos ?? pedir(carga, antes, depois, opcoes.ignoreTrimWhitespace, token).then(b => (guardado.guardar(b), b)),
                            calcularDetalhes(monaco, original, modificado, opcoes, token),
                        ]);
                        if (!blocos || token.isCancellationRequested) return detalhe;
                        return montarDiff(blocos, detalhe, antes, depois);
                    },
                };
            },
        },
    });

    return {
        marcar: (original, carga) => cargas.set(original, carga),
        receber: ({ pedido, blocos }) => esperas.get(pedido)?.(blocos),
    };
}

function montarDiff(blocos, detalhe, antes, depois) {
    const chave = (e, d) => [e.startLineNumber, e.endLineNumberExclusive, d.startLineNumber, d.endLineNumberExclusive].join(',');
    const detalhes = new Map(detalhe.changes.map(m => [chave(m.original, m.modified), m]));
    const changes = blocos.map(({ aIni, aLen, bIni, bLen }) => {
        const e = new LineRange(aIni + 1, aIni + aLen + 1);
        const d = new LineRange(bIni + 1, bIni + bLen + 1);
        const existente = detalhes.get(chave(e, d));
        if (existente) return existente;
        const bloco = new DetailedLineRangeMapping(e, d);
        return new DetailedLineRangeMapping(e, d, [bloco.toRangeMapping2(antes, depois)]);
    });
    return { ...detalhe, changes, identical: changes.length === 0 && detalhe.identical, quitEarly: false };
}

// A substituicao precisa acontecer antes de as linguagens inicializarem os servicos standalone.
export const diffSvn = ligarDiffSvn(window.chrome?.webview);
