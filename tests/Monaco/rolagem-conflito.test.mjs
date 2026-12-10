import assert from 'node:assert/strict';
import test from 'node:test';
import { ligarRolagemDoConflito } from '../../src/GitStation.App/Monaco/rolagem-conflito.js';

const monaco = {
    Range: class { constructor(startLineNumber) { this.startLineNumber = startLineNumber; } },
    editor: { TrackedRangeStickiness: { NeverGrowsWhenTypingAtEdges: 1 } },
};

function editor(total, altura) {
    let y = 0;
    let x = 0;
    let ouvir;
    let marcas;
    return {
        getModel: () => ({ getLineCount: () => total }),
        createDecorationsCollection: () => ({ set: dados => { marcas = dados; }, getRange: i => marcas[i].range, clear: () => { marcas = []; } }),
        onDidScrollChange: callback => { ouvir = callback; },
        getTopForLineNumber: linha => (linha - 1) * altura,
        getBottomForLineNumber: linha => linha * altura,
        getScrollTop: () => y,
        getScrollLeft: () => x,
        saveViewState: () => ({ viewState: { firstPosition: { lineNumber: Math.floor(y / altura) + 1 } } }),
        setScrollTop(valor) {
            if (valor === y) return;
            y = valor;
            ouvir?.({ scrollTopChanged: true });
        },
        setScrollLeft(valor) {
            if (valor === x) return;
            x = valor;
            ouvir?.({ scrollLeftChanged: true, scrollLeft: x });
        },
        inserirLinhas(antes, quantidade) {
            total += quantidade;
            for (const { range } of marcas)
                if (range.startLineNumber >= antes) range.startLineNumber += quantidade;
        },
    };
}

test('acompanha a linha equivalente nos dois sentidos, inclusive com alturas diferentes', () => {
    const entrando = editor(100, 20);
    const resultado = editor(110, 30);
    const rolagem = ligarRolagemDoConflito(monaco, entrando, resultado);
    rolagem.definir([[0, 0], [10, 10], [10, 20], [100, 110]]);

    entrando.setScrollTop(410);
    assert.equal(resultado.getScrollTop(), 915);

    resultado.setScrollTop(1230);
    assert.equal(entrando.getScrollTop(), 620);

    resultado.setScrollLeft(150);
    assert.equal(entrando.getScrollLeft(), 150);
    entrando.setScrollLeft(75);
    assert.equal(resultado.getScrollLeft(), 75);
});

test('mantém as referências após editar e suspende o vínculo durante a navegação explícita', () => {
    const entrando = editor(100, 20);
    const resultado = editor(100, 20);
    const rolagem = ligarRolagemDoConflito(monaco, entrando, resultado);
    rolagem.definir([[0, 0], [10, 10], [100, 100]]);
    resultado.inserirLinhas(11, 5);

    entrando.setScrollTop(200);
    assert.equal(resultado.getScrollTop(), 300);

    rolagem.suspender(() => resultado.setScrollTop(900));
    assert.equal(entrando.getScrollTop(), 200);
    resultado.setScrollTop(1000);
    assert.equal(entrando.getScrollTop(), 900);

    rolagem.limpar();
    entrando.setScrollTop(300);
    assert.equal(resultado.getScrollTop(), 1000);
});
