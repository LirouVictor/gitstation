// Comparação de trechos enormes no worker do Monaco. O Myers dele visita, a cada passo, todas as diagonais já alcançadas:
// uma linha alterada encostada em 800 novas custa mais de 1 bilhão de visitas. Passando de um limite, este módulo monta a
// tabela da maior subsequência comum com 32 posições por operação (Hyyrö, 2004) e tira dela o mesmo caminho do Myers.
import { DiffAlgorithmResult, InfiniteTimeout, SequenceDiff } from './node_modules/monaco-editor/esm/vs/editor/common/diff/defaultLinesDiffComputer/algorithms/diffAlgorithm.js';
import { MyersDiffAlgorithm } from './node_modules/monaco-editor/esm/vs/editor/common/diff/defaultLinesDiffComputer/algorithms/myersDiffAlgorithm.js';
import { OffsetRange } from './node_modules/monaco-editor/esm/vs/editor/common/core/ranges/offsetRange.js';

// Até aqui (~0,1 s, ou uns 4 mil caracteres acrescentados num trecho) a comparação é sempre a do Monaco.
const VISITAS_MINIMAS = 4_000_000;
// Uma visita custa ~12 operações da tabela. Acima do mínimo, o Myers segue até gastar o dobro do que a tabela custaria:
// quando os dois se equivalem (muitas linhas seguidas com um caractere trocado), quase sempre ele termina antes da troca.
const OPERACOES_POR_VISITA = 6;
// Tabela que levaria minutos e centenas de MB: fica com o Monaco.
const OPERACOES_MAXIMAS = 4e10;

const limiteDeVisitas = operacoes => Math.max(VISITAS_MINIMAS, operacoes / OPERACOES_POR_VISITA);

/** Troca a comparação do Monaco nos trechos acima do limite. Devolve a função que desfaz a troca. */
export function ligarComparacaoLonga(limiteDe = limiteDeVisitas) {
    const doMonaco = MyersDiffAlgorithm.prototype.compute;
    MyersDiffAlgorithm.prototype.compute = function (antes, depois, prazo = InfiniteTimeout.instance) {
        const operacoes = Math.ceil(antes.length / 32) * depois.length;
        if (operacoes > OPERACOES_MAXIMAS) return doMonaco.call(this, antes, depois, prazo);
        const limite = new LimiteDeVisitas(antes.length, depois.length, limiteDe(operacoes), prazo);
        const resultado = doMonaco.call(this, antes, depois, limite);
        return limite.passou ? new DiffAlgorithmResult(compararPorTabela(antes, depois), false) : resultado;
    };
    return () => { MyersDiffAlgorithm.prototype.compute = doMonaco; };
}

/** O prazo que o Myers consulta uma vez por passo: vence quando as diagonais visitadas passam do limite. */
class LimiteDeVisitas {
    constructor(antes, depois, maximo, prazo) {
        Object.assign(this, { antes, depois, maximo, prazo, passo: 0, visitas: 0, passou: false });
    }

    isValid() {
        this.passo++;
        this.visitas += (Math.min(this.passo, this.antes) + Math.min(this.passo, this.depois)) / 2;
        this.passou = this.visitas > this.maximo;
        return !this.passou && this.prazo.isValid();
    }
}

/**
 * O caminho do Myers, lido da tabela de trás para a frente: incluir vem antes de retirar, e retirar antes de casar, sempre
 * que a subsequência comum não encurta. O lado menor fica nas colunas. A ida guarda uma linha por bloco; a volta refaz as do
 * bloco em que está, só até a coluna atual.
 */
export function compararPorTabela(antes, depois) {
    const incluirMudaColuna = depois.length <= antes.length;
    const [linhas, colunas] = incluirMudaColuna ? [antes, depois] : [depois, antes];
    const posicoes = new Posicoes(colunas);
    const palavras = posicoes.palavras;
    const bloco = Math.ceil(Math.sqrt(linhas.length / 2));
    const guardadas = guardarLinhas(linhas, posicoes, bloco);
    const iguais = new Int32Array(bloco * palavras);
    const subiu = new Int32Array(bloco * palavras);
    const diferencas = [];
    let [l, c] = [linhas.length, colunas.length];
    let [fimL, fimC] = [l, c];
    const anotar = (inicioL, inicioC) => {
        if (inicioL === fimL && inicioC === fimC) return;
        const faixas = [new OffsetRange(inicioL, fimL), new OffsetRange(inicioC, fimC)];
        diferencas.push(incluirMudaColuna ? new SequenceDiff(faixas[0], faixas[1]) : new SequenceDiff(faixas[1], faixas[0]));
    };
    while (l > 0 && c > 0) {
        const inicio = Math.floor((l - 1) / bloco) * bloco;
        refazerBloco(linhas, posicoes, guardadas.pop(), inicio, l, (c + 31) >>> 5, iguais, subiu);
        while (l > inicio && c > 0) {
            const palavra = (l - 1 - inicio) * palavras + ((c - 1) >>> 5);
            const bit = 1 << ((c - 1) & 31);
            const colunaSobra = (iguais[palavra] & bit) !== 0;
            const linhaSobra = (subiu[palavra] & bit) === 0;
            if (colunaSobra && (incluirMudaColuna || !linhaSobra)) c--;
            else if (linhaSobra) l--;
            else {
                anotar(l, c);
                fimL = --l;
                fimC = --c;
            }
        }
    }
    anotar(0, 0);
    return diferencas.reverse();
}

function guardarLinhas(linhas, posicoes, bloco) {
    const atual = new Int32Array(posicoes.palavras).fill(-1);
    const subiu = new Int32Array(posicoes.palavras);
    const guardadas = [];
    for (let l = 0; l < linhas.length; l++) {
        if (l % bloco === 0) guardadas.push(atual.slice());
        posicoes.avancar(linhas.getElement(l), atual, subiu, 0, posicoes.palavras);
    }
    return guardadas;
}

function refazerBloco(linhas, posicoes, primeira, inicio, fim, usadas, iguais, subiu) {
    subiu.fill(0);
    for (let l = inicio; l < fim; l++) {
        const base = (l - inicio) * posicoes.palavras;
        if (l === inicio) iguais.set(primeira.subarray(0, usadas));
        else iguais.copyWithin(base, base - posicoes.palavras, base - posicoes.palavras + usadas);
        posicoes.avancar(linhas.getElement(l), iguais, subiu, base, usadas);
    }
}

/** Onde cada símbolo aparece nas colunas: a linha inteira de bits quando ele é comum, só as palavras com bits quando é raro. */
class Posicoes {
    constructor(colunas) {
        this.palavras = (colunas.length + 31) >>> 5;
        const contagem = new Map();
        for (let c = 0; c < colunas.length; c++) contagem.set(colunas.getElement(c), (contagem.get(colunas.getElement(c)) ?? 0) + 1);
        this.densas = new Map();
        this.raras = new Map();
        for (const [simbolo, vezes] of contagem) {
            if (vezes * 4 >= this.palavras) this.densas.set(simbolo, new Int32Array(this.palavras));
            else this.raras.set(simbolo, []);
        }
        for (let c = 0; c < colunas.length; c++) this.marcar(colunas.getElement(c), c >>> 5, 1 << (c & 31));
    }

    marcar(simbolo, palavra, bit) {
        const densa = this.densas.get(simbolo);
        if (densa) {
            densa[palavra] |= bit;
            return;
        }
        const pares = this.raras.get(simbolo);
        if (pares.at(-2) === palavra) pares[pares.length - 1] |= bit;
        else pares.push(palavra, bit);
    }

    /**
     * Passa para a próxima linha da tabela. Em "iguais", o bit de uma coluna fica ligado quando ela não aumenta a subsequência
     * comum em relação à coluna anterior; em "subiu", quando esta linha aumenta em relação à linha anterior.
     */
    avancar(simbolo, iguais, subiu, base, palavras) {
        const densa = this.densas.get(simbolo);
        if (densa) {
            let vai = 0;
            for (let p = 0; p < palavras; p++) vai = somarPalavra(iguais, subiu, base + p, densa[p], vai);
            return;
        }
        const pares = this.raras.get(simbolo);
        if (!pares) return;
        let vai = 0;
        for (let i = 0, p = 0; i < pares.length || vai; p++) {
            if (!vai) p = pares[i];
            if (p >= palavras) return;
            const temPar = i < pares.length && pares[i] === p;
            vai = somarPalavra(iguais, subiu, base + p, temPar ? pares[i + 1] : 0, vai);
            if (temPar) i += 2;
        }
    }
}

function somarPalavra(iguais, subiu, posicao, casam, vai) {
    const v = iguais[posicao];
    const u = v & casam;
    const soma = (v + u + vai) | 0;
    const saida = u | (v & ~soma);
    iguais[posicao] = soma | (v & ~u);
    subiu[posicao] = saida;
    return saida >>> 31;
}
