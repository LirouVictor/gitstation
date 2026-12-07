import { texto } from './localizacao.js';

const FonteDoFiltro = 'gitstation-conflitos-pendentes';
const Contexto = 3;

function separar(inicio, fim, bloqueios) {
    const partes = [];
    for (const b of bloqueios) {
        if (b.fim <= inicio) continue;
        if (b.inicio >= fim) break;
        if (inicio < b.inicio) partes.push([inicio, b.inicio]);
        inicio = Math.max(inicio, b.fim);
    }
    if (inicio < fim) partes.push([inicio, fim]);
    return partes;
}

export function criarRealceDeConflito(monaco, diff) {
    const editores = [diff.getOriginalEditor(), diff.getModifiedEditor()];
    const realces = editores.map(e => e.createDecorationsCollection());

    return {
        atualizar(conflitos, total) {
            const mudancas = diff.getDiffComputationResult()?.changes2 ?? [];
            for (const [i, colecao] of realces.entries()) {
                const [lado, outro, caracteres] = i === 0
                    ? ['original', 'modified', 'originalRange'] : ['modified', 'original', 'modifiedRange'];
                const bloqueios = conflitos[i].filter(c => c.fim > c.inicio).sort((a, b) => a.inicio - b.inicio);
                const decoracoes = [];
                for (const mudanca of mudancas) {
                    const faixa = mudanca[lado];
                    if (faixa.isEmpty) continue;
                    const substituicao = !mudanca[outro].isEmpty;
                    const classe = substituicao ? 'gs-diff-alterado' : i === 0 ? 'gs-diff-removido' : 'gs-diff-adicionado';
                    for (const [inicio, fim] of separar(faixa.startLineNumber, faixa.endLineNumberExclusive, bloqueios))
                        decoracoes.push({ range: new monaco.Range(inicio, 1, fim - 1, 1),
                            options: { isWholeLine: true, className: classe } });
                    if (!substituicao) continue;
                    for (const trecho of mudanca.innerChanges ?? []) {
                        const range = trecho[caracteres];
                        if (!range.isEmpty() && !bloqueios.some(b => range.startLineNumber < b.fim && range.endLineNumber >= b.inicio))
                            decoracoes.push({ range, options: { inlineClassName: 'gs-diff-palavra' } });
                    }
                }
                for (const { numero, inicio, fim } of conflitos[i]) {
                    decoracoes.push({ range: new monaco.Range(inicio, 1, Math.max(inicio, fim - 1), 1),
                        options: { isWholeLine: true, className: fim > inicio ? 'gs-conflito-lado' : undefined,
                            linesDecorationsClassName: 'gs-conflito-margem', linesDecorationsTooltip: texto('MonacoConflitoDeTotal', 'Conflito {0} de {1}', numero, total) } });
                }
                colecao.set(decoracoes);
            }
        },
        limpar() { realces.forEach(c => c.clear()); },
    };
}

export function filtrarLinhasDoConflito(monaco, editor, faixas, ativo) {
    const ocultas = [];
    if (ativo && editor.getModel()) {
        const fim = editor.getModel().getLineCount() + 1;
        const contexto = faixas.map(f => ({ inicio: Math.max(1, f.inicio - Contexto), fim: Math.min(fim, Math.max(f.inicio + 1, f.fim) + Contexto) }))
            .sort((a, b) => a.inicio - b.inicio);
        // Mesmo sem texto neste lado, deixe uma linha disponível para o Monaco.
        if (contexto.length === 0) contexto.push({ inicio: 1, fim: 2 });
        for (const [inicio, limite] of separar(1, fim, contexto))
            ocultas.push(new monaco.Range(inicio, 1, limite - 1, 1));
    }
    editor.setHiddenAreas(ocultas, FonteDoFiltro);
}
