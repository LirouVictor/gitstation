import { WorkerBasedDiffProviderFactoryService } from './node_modules/monaco-editor/esm/vs/editor/browser/widget/diffEditor/diffProviderFactoryService.js';
import { StandaloneServices } from './node_modules/monaco-editor/esm/vs/editor/standalone/browser/standaloneServices.js';
import { IInstantiationService } from './node_modules/monaco-editor/esm/vs/platform/instantiation/common/instantiation.js';
import { LineRange } from './node_modules/monaco-editor/esm/vs/editor/common/core/ranges/lineRange.js';
import { DetailedLineRangeMapping } from './node_modules/monaco-editor/esm/vs/editor/common/diff/rangeMapping.js';

function ligarDiffSvn(host) {
    const cargas = new WeakMap();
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
                            return monaco.computeDiff(original, modificado, opcoes, token);

                        const antes = original.getLinesContent();
                        const depois = modificado.getLinesContent();
                        const [blocos, detalhe] = await Promise.all([
                            pedir(carga, antes, depois, opcoes.ignoreTrimWhitespace, token),
                            monaco.computeDiff(original, modificado, opcoes, token),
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
