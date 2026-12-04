export function texto(chave, padrao, ...valores) {
    const frase = globalThis.gitstationLocalizacao?.textos?.[chave] ?? padrao;
    return frase.replace(/\{(\d+)\}/g, (marcador, indice) => valores[Number(indice)] ?? marcador);
}

export function localizarPagina() {
    for (const [id, atributo, chave] of [
        ['diff', 'aria-label', 'MonacoComparacao'],
        ['divisoria-conflito', 'aria-label', 'MonacoAlturaComparacao'],
        ['divisoria-conflito', 'title', 'MonacoRedimensionar'],
        ['resultado', 'aria-label', 'MonacoResultado'],
        ['blame', 'aria-label', 'MonacoBlame'],
        ['blame-coluna', 'aria-label', 'MonacoCommitsPorTrecho'],
    ]) {
        const elemento = document.getElementById(id);
        elemento.setAttribute(atributo, texto(chave, elemento.getAttribute(atributo) ?? ''));
    }
    const faixa = document.querySelector('#divisoria-conflito span');
    faixa.textContent = texto('MonacoBarraResultado', faixa.textContent);
}
