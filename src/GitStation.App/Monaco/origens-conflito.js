import { texto } from './localizacao.js';
import { rotuloDeOrigem } from './etiquetas-conflito.js';

function primeiroBloco(blocos, linha) {
    let inicio = 0;
    let fim = blocos.length;
    while (inicio < fim) {
        const meio = (inicio + fim) >>> 1;
        if (blocos[meio].fim < linha) inicio = meio + 1;
        else fim = meio;
    }
    return inicio;
}

const escapar = (valor) => valor.replace(/[!-/:-@\[-`{-~]/g, '\\$&');

export function commitNaLinha(blocos, linha) {
    const bloco = blocos[primeiroBloco(blocos, linha)];
    return bloco?.inicio <= linha ? bloco : null;
}

export function dicaDaLinha(blocos, linha, tipo = null, commit = null) {
    const origem = commit ?? commitNaLinha(blocos, linha);
    const contents = tipo ? [{ value: tipo === 'removido'
        ? texto('MonacoOrigemRemovidaPeloCherryPick', 'Removido pelo cherry-pick') : rotuloDeOrigem(tipo) }] : [];
    if (origem) contents.push({ value: `**${origem.curto}** · ${escapar(origem.autor)}\n\n${escapar(origem.resumo)}` });
    return contents.length ? { contents } : null;
}

// A posição aproximada usada na navegação pode abranger linhas vizinhas. Só atribua o trecho que conferiu com o modelo.
export function dicaDoTrecho(blocos, modelo, inicio, tamanho, linhas) {
    if (!blocos.length || inicio < 0 || !tamanho || tamanho !== linhas.length ||
        inicio + tamanho > modelo.getLineCount() || linhas.some((linha, i) => modelo.getLineContent(inicio + i + 1) !== linha)) return null;
    const fim = inicio + tamanho;
    const trechos = [];
    let restantes = 0;
    for (let i = primeiroBloco(blocos, inicio + 1); i < blocos.length && blocos[i].inicio <= fim; i++) {
        const b = blocos[i];
        if (trechos.length === 8) { restantes++; continue; }
        const de = Math.max(inicio + 1, b.inicio);
        const ate = Math.min(fim, b.fim);
        const faixa = de === ate ? String(de) : `${de}–${ate}`;
        trechos.push(`- ${faixa} · **${b.curto}** · ${escapar(b.resumo)}`);
    }
    if (!trechos.length) return null;
    if (restantes) trechos.push(`- ${texto('MonacoOutrosTrechosDeOrigem', '… e mais {0} trechos', restantes)}`);
    return { value: `**${texto('MonacoOrigensNoTrecho', 'Commits neste trecho')}**\n\n${trechos.join('\n')}` };
}
