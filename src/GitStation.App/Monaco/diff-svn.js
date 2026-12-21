import { WorkerBasedDiffProviderFactoryService } from './node_modules/monaco-editor/esm/vs/editor/browser/widget/diffEditor/diffProviderFactoryService.js';
import { StandaloneServices } from './node_modules/monaco-editor/esm/vs/editor/standalone/browser/standaloneServices.js';
import { IInstantiationService } from './node_modules/monaco-editor/esm/vs/platform/instantiation/common/instantiation.js';
import { LineRange } from './node_modules/monaco-editor/esm/vs/editor/common/core/ranges/lineRange.js';
import { DetailedLineRangeMapping } from './node_modules/monaco-editor/esm/vs/editor/common/diff/rangeMapping.js';

function ligarDiffSvn(host) {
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
                            return monaco.computeDiff(original, modificado, opcoes, token);

                        const antes = original.getLinesContent();
                        const depois = modificado.getLinesContent();
                        const guardado = guardados(original, modificado, antes, depois, opcoes.ignoreTrimWhitespace);
                        const [blocos, detalhe] = await Promise.all([
                            guardado.blocos ?? pedir(carga, antes, depois, opcoes.ignoreTrimWhitespace, token).then(b => (guardado.guardar(b), b)),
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
