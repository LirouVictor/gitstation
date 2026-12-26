import assert from 'node:assert/strict';
import test from 'node:test';
import { DefaultLinesDiffComputer } from '../../src/GitStation.App/Monaco/node_modules/monaco-editor/esm/vs/editor/common/diff/defaultLinesDiffComputer/defaultLinesDiffComputer.js';
import { MyersDiffAlgorithm } from '../../src/GitStation.App/Monaco/node_modules/monaco-editor/esm/vs/editor/common/diff/defaultLinesDiffComputer/algorithms/myersDiffAlgorithm.js';
import { compararPorTabela, ligarComparacaoLonga } from '../../src/GitStation.App/Monaco/comparacao-longa.js';

// O Monaco sem a troca é a referência: estes testes precisam do node_modules (npm ci em src/GitStation.App/Monaco).
const doMonaco = MyersDiffAlgorithm.prototype.compute;
let semente = 29;
const sortear = n => (semente = (Math.imul(semente, 1103515245) + 12345) >>> 0, (semente >>> 8) % n);
const varios = (n, criar) => Array.from({ length: n }, (_, i) => criar(i));
const sequencia = itens => ({ length: itens.length, getElement: i => itens[i] });
const texto = diferencas => diferencas.map(d => `${d.seq1Range}${d.seq2Range}`).join(' ');
const editados = diferencas => diferencas.reduce((n, d) => n + d.seq1Range.length + d.seq2Range.length, 0);
const palavras = 'if return var valor total cliente pedido lista = == + ( ) { } ; , "ação" // conteúdo 0 42 null novo antigo'.split(' ');
const linha = () => ' '.repeat(4 * sortear(4)) + varios(1 + sortear(12), () => palavras[sortear(palavras.length)]).join(sortear(4) ? ' ' : '');
const linhas = n => varios(n, linha);
const mexer = l => l.replace(/\S+/, palavras[sortear(palavras.length)]);

function comparar(antes, depois, ignoreTrimWhitespace = true) {
    return new DefaultLinesDiffComputer().computeDiff(antes, depois, { ignoreTrimWhitespace, maxComputationTimeMs: 0, computeMoves: true });
}

function compararComTroca(antes, depois, ignorarEspacos, limite) {
    const desligar = ligarComparacaoLonga(limite);
    try { return comparar(antes, depois, ignorarEspacos); } finally { desligar(); }
}

test('a tabela dá o mesmo caminho do Myers em todos os pares curtos', () => {
    for (const [letras, tamanho] of [[2, 6], [3, 4]]) {
        const textos = [];
        for (let nivel = [[]], n = 1; n <= tamanho; n++) textos.push(...(nivel = nivel.flatMap(t => varios(letras, l => [...t, l]))));
        for (const a of textos)
            for (const b of textos)
                assert.equal(texto(compararPorTabela(sequencia(a), sequencia(b))), texto(doMonaco(sequencia(a), sequencia(b)).diffs), `${a} | ${b}`);
    }
});

test('a tabela dá o mesmo caminho em pares aleatórios, e nunca um mais longo', () => {
    for (let i = 0; i < 400; i++) {
        const [letras, tamanho] = [2 + sortear([1, 5, 40, 300][i % 4]), [40, 90, 600][i % 3]];
        const curto = varios(1 + sortear(tamanho), () => sortear(letras));
        const longo = i % 2 ? varios(1 + sortear(900), () => sortear(letras))
            : curto.flatMap(s => sortear(9) ? [s] : varios(sortear(60), () => sortear(letras)));
        if (longo.length === 0) continue;
        for (const [a, b] of [[curto, longo], [longo, curto]]) {
            const [tabela, monaco] = [compararPorTabela(sequencia(a), sequencia(b)), doMonaco(sequencia(a), sequencia(b)).diffs];
            // O Myers do Monaco lê fora do vetor (NaN) quando o lado novo é menor e ímpar, e pode dar um caminho mais longo.
            if (b.length < a.length && b.length % 2) assert.ok(editados(tabela) <= editados(monaco));
            else assert.equal(texto(tabela), texto(monaco));
        }
    }
});

test('trecho com muitas linhas novas ou trocadas tem os mesmos detalhes com e sem a troca', () => {
    for (let i = 0; i < 60; i++) {
        const [comeco, fim, novas] = [linhas(4), linhas(4), linhas(20 + sortear(40))];
        const alterada = linha() + ' antiga';
        const antes = [...comeco, ...(i % 3 ? [alterada] : linhas(20 + sortear(30))), ...fim];
        const depois = [...comeco, ...novas.slice(0, 3), mexer(alterada), ...novas.slice(3), ...fim];
        assert.deepEqual(compararComTroca(antes, depois, i % 2 === 0, () => 0), comparar(antes, depois, i % 2 === 0));
    }
});

test('uma linha alterada encostada em 8 mil novas termina e não tira o detalhe das mudanças pequenas', { timeout: 60_000 }, () => {
    const base = varios(2000, i => `${i} ${linha()}`);
    const antes = [...base.slice(0, -1), 'última antiga'];
    const pequenas = base.map((l, i) => i % 200 === 7 ? `${l} alterada` : l);
    const enorme = compararComTroca(antes, [...pequenas, ...varios(8000, i => `nova ${i} ${linha()}`)]);
    assert.equal(enorme.hitTimeout, false);
    assert.equal(enorme.changes.length, 11);
    assert.deepEqual(enorme.changes.slice(0, 10), comparar(base, pequenas).changes);
    assert.ok(enorme.changes[10].innerChanges.length > 0);
});
