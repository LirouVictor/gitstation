// Projeta um lado sobre as linhas da base. O excesso de uma substituição vira inserção na fronteira seguinte.
function projetar(total, blocos) {
    const linhas = new Int32Array(total);
    const insercoes = new Map();
    let a = 0;
    let b = 0;
    for (const { aIni, aLen, bIni, bLen } of blocos) {
        while (a < aIni) linhas[a++] = ++b;
        const comuns = Math.min(aLen, bLen);
        for (let i = 0; i < comuns; i++) linhas[aIni + i] = bIni + i + 1;
        a = aIni + aLen;
        b = bIni + bLen;
        if (bLen > comuns) {
            const anterior = insercoes.get(a);
            insercoes.set(a, [anterior?.[0] ?? bIni + comuns + 1, (anterior?.[1] ?? 0) + bLen - comuns]);
        }
    }
    while (a < total) linhas[a++] = ++b;
    return { linhas, insercoes };
}

export function alinharComparacao({ atual, entrando, tamanhos }) {
    const total = tamanhos[1];
    const esquerda = projetar(total, atual);
    const direita = projetar(total, entrando);
    const linhas = [];
    for (let i = 0; i <= total; i++) {
        const [de, n] = esquerda.insercoes.get(i) ?? [0, 0];
        const [para, m] = direita.insercoes.get(i) ?? [0, 0];
        for (let j = 0; j < Math.max(n, m); j++) linhas.push([j < n ? de + j : 0, 0, j < m ? para + j : 0]);
        if (i < total) linhas.push([esquerda.linhas[i], i + 1, direita.linhas[i]]);
    }
    return linhas;
}

export function mudancasDoLado(blocos) {
    return blocos.filter(b => b.bLen).map(b => ({ inicio: b.bIni + 1, fim: b.bIni + b.bLen }));
}

// Uma linha já presente na base pode ter mudado de número em consequência de inserções ou remoções anteriores.
export function linhaCorrespondenteNaBase(blocos, linha) {
    let inicio = 0;
    let fim = blocos.length;
    while (inicio < fim) {
        const meio = (inicio + fim) >>> 1;
        if (blocos[meio].bIni + blocos[meio].bLen < linha) inicio = meio + 1;
        else fim = meio;
    }
    const ultimo = blocos[inicio - 1];
    return ultimo ? linha + ultimo.aIni + ultimo.aLen - ultimo.bIni - ultimo.bLen : linha;
}
