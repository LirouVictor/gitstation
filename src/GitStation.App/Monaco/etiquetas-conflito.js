import { texto } from './localizacao.js';

function acrescentar(faixas, inicio, fim, tipo) {
    if (inicio > fim) return;
    const ultima = faixas.at(-1);
    if (ultima?.tipo === tipo && ultima.fim + 1 === inicio) ultima.fim = fim;
    else faixas.push({ inicio, fim, tipo });
}

export function classificarComparacao({ entrando, tamanhos }) {
    const recebido = [];
    const base = [];
    let inicio = 1;
    for (const { aIni, aLen, bIni, bLen } of entrando) {
        acrescentar(recebido, inicio, bIni, 'base');
        acrescentar(recebido, bIni + 1, bIni + bLen, 'recebido');
        acrescentar(base, aIni + 1, aIni + aLen, 'removido');
        inicio = bIni + bLen + 1;
    }
    acrescentar(recebido, inicio, tamanhos[2], 'base');
    return { recebido, base };
}

export function primeiraFaixa(faixas, linha) {
    let inicio = 0;
    let fim = faixas.length;
    while (inicio < fim) {
        const meio = (inicio + fim) >>> 1;
        if (faixas[meio].fim < linha) inicio = meio + 1;
        else fim = meio;
    }
    return inicio;
}

export function tipoNaLinha(faixas, linha) {
    const faixa = faixas?.[primeiraFaixa(faixas, linha)];
    return faixa?.inicio <= linha ? faixa.tipo : null;
}

export function rotuloDeOrigem(tipo) {
    if (tipo === 'recebido') return texto('MonacoOrigemDoCherryPick', 'Do cherry-pick');
    if (tipo === 'removido') return texto('MonacoOrigemRemovida', 'Removido');
    return texto('MonacoOrigemJaNaBase', 'Já estava na base');
}

export function criarEtiquetas(monaco, editor) {
    const largura = 112;
    const larguraOriginal = editor.getOption(monaco.editor.EditorOption.lineDecorationsWidth);
    const coluna = document.createElement('div');
    coluna.className = 'gs-origens-coluna';
    coluna.setAttribute('aria-hidden', 'true');
    // O nó da vista do Monaco é substituído em setModel. A margem pertence ao contêiner do editor.
    const contenedor = editor.getContainerDomNode();
    if (getComputedStyle(contenedor).position === 'static') contenedor.style.position = 'relative';
    contenedor.append(coluna);
    const fundos = editor.createDecorationsCollection();
    let faixas = [];
    let quadro = 0;

    function desenhar() {
        quadro = 0;
        if (!faixas.length) return;
        const layout = editor.getLayoutInfo();
        coluna.style.left = (layout.contentLeft - largura) + 'px';
        coluna.style.right = (layout.verticalScrollbarWidth + 1) + 'px';
        coluna.style.bottom = layout.horizontalScrollbarHeight + 'px';
        const topoDaVista = editor.getScrollTop();
        const elementos = [];
        for (const visivel of editor.getVisibleRanges()) {
            for (let i = primeiraFaixa(faixas, visivel.startLineNumber); i < faixas.length; i++) {
                const faixa = faixas[i];
                if (faixa.inicio > visivel.endLineNumber) break;
                const linha = Math.max(visivel.startLineNumber, faixa.inicio);
                const posicao = editor.getScrolledVisiblePosition({ lineNumber: linha, column: 1 });
                if (!posicao) continue;
                const etiqueta = document.createElement('span');
                etiqueta.className = 'gs-origem-' + faixa.tipo;
                etiqueta.style.lineHeight = posicao.height + 'px';
                etiqueta.textContent = rotuloDeOrigem(faixa.tipo);
                if (faixa.tipo === 'base') {
                    const fim = Math.min(visivel.endLineNumber, faixa.fim);
                    const base = editor.getBottomForLineNumber(fim) - topoDaVista;
                    const contorno = document.createElement('div');
                    contorno.className = 'gs-origem-contorno-base';
                    contorno.style.top = posicao.top + 'px';
                    contorno.style.height = (base - posicao.top) + 'px';
                    contorno.append(etiqueta);
                    elementos.push(contorno);
                } else if (posicao.top >= 0) {
                    etiqueta.style.top = posicao.top + 'px';
                    elementos.push(etiqueta);
                }
            }
        }
        coluna.replaceChildren(...elementos);
    }

    function agendar() {
        if (faixas.length && !quadro) quadro = requestAnimationFrame(desenhar);
    }

    editor.onDidScrollChange(agendar);
    editor.onDidLayoutChange(agendar);
    editor.onDidChangeHiddenAreas(agendar);
    editor.onDidDispose(() => cancelAnimationFrame(quadro));

    return (novas) => {
        if (faixas === novas) return;
        faixas = novas;
        coluna.replaceChildren();
        // A decoração acompanha cada linha real, inclusive com rolagem, lacunas e trechos recolhidos.
        fundos.set(novas.filter(faixa => faixa.tipo !== 'base').map(({ inicio, fim, tipo }) => ({
            range: new monaco.Range(inicio, 1, fim, 1),
            options: { isWholeLine: true, marginClassName: 'gs-origem-margem-' + tipo },
        })));
        editor.updateOptions({ lineDecorationsWidth: larguraOriginal + (novas.length ? largura : 0) });
        agendar();
    };
}
