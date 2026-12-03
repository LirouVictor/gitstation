const limitePorLado = 500;

export function criarNavegacaoDeOcorrencias(monaco, diff) {
    const lados = [diff.getOriginalEditor(), diff.getModifiedEditor()].map((editor) => ({
        editor, realces: editor.createDecorationsCollection(), ativo: editor.createDecorationsCollection(),
    }));
    let texto;
    let ocorrencias = [];
    let indice = -1;
    let limitada = false;

    function buscarNoLado(lado, original, mudancas) {
        const modelo = lado.editor.getModel();
        const encontrados = [];
        for (const [mudanca, m] of mudancas.entries()) {
            const inicio = original ? m.originalStartLineNumber : m.modifiedStartLineNumber;
            const fim = original ? m.originalEndLineNumber : m.modifiedEndLineNumber;
            if (inicio <= 0 || fim < inicio) continue;
            const intervalo = new monaco.Range(inicio, 1, fim, modelo.getLineMaxColumn(fim));
            const vagas = limitePorLado - encontrados.length;
            const achados = modelo.findMatches(texto, intervalo, false, false, null, false, vagas + 1);
            encontrados.push(...achados.slice(0, vagas).map(({ range }) => ({ faixa: range, lado, original, mudanca })));
            if (achados.length > vagas) {
                limitada = true;
                break;
            }
        }
        lado.realces.set(encontrados.map(({ faixa }) => ({ range: faixa, options: { inlineClassName: 'gs-busca-no-diff' } })));
        return encontrados;
    }

    function destacarAtual() {
        const alvo = ocorrencias[indice];
        for (const lado of lados)
            lado.ativo.set(alvo?.lado === lado ? [{ range: alvo.faixa, options: { inlineClassName: 'gs-busca-no-diff-atual' } }] : []);
        return alvo;
    }

    return {
        redefinir(termo) {
            texto = termo;
            ocorrencias = [];
            indice = -1;
            limitada = false;
            for (const lado of lados) {
                lado.realces.clear();
                lado.ativo.clear();
            }
        },
        atualizar(mudancas) {
            if (!texto) return;
            const anterior = ocorrencias[indice];
            limitada = false;
            ocorrencias = [
                ...buscarNoLado(lados[0], true, mudancas),
                ...buscarNoLado(lados[1], false, mudancas),
            ].sort((a, b) => a.mudanca - b.mudanca || Number(b.original) - Number(a.original) || monaco.Range.compareRangesUsingStarts(a.faixa, b.faixa));
            indice = ocorrencias.findIndex(o => anterior && o.lado === anterior.lado && o.faixa.equalsRange(anterior.faixa));
            if (indice < 0 && ocorrencias.length > 0) indice = 0;
            const alvo = destacarAtual();
            return anterior ? undefined : alvo;
        },
        mover(passo) {
            if (ocorrencias.length < 2) return;
            indice = (indice + passo + ocorrencias.length) % ocorrencias.length;
            return destacarAtual();
        },
        estado: () => texto ? { indice, total: ocorrencias.length, limitada } : null,
    };
}
