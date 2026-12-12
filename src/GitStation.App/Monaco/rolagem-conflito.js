// O próprio diff mantém os dois painéis superiores alinhados. Só o painel direito precisa se comunicar com o resultado.
export function ligarRolagemDoConflito(monaco, entrando, resultado) {
    const marcas = resultado.createDecorationsCollection();
    let ancoras = [];
    let tamanhoInicial = 0;
    let emCurso = false;
    let habilitada = true;

    function suspender(acao) {
        const anterior = emCurso;
        emCurso = true;
        try { acao(); }
        finally { emCurso = anterior; }
    }

    function coordenada(indice, lado) {
        const [linhaEntrando, linhaResultado] = ancoras[indice];
        if (lado === 0) return linhaEntrando;
        if (linhaResultado >= tamanhoInicial) return resultado.getModel().getLineCount();
        return (marcas.getRange(indice)?.startLineNumber ?? linhaResultado + 1) - 1;
    }

    function mapear(posicao, lado) {
        if (posicao <= 0) return 0;
        // A última âncora na mesma linha passa pelo fim de uma inserção ou exclusão.
        let inicio = 0;
        let fim = ancoras.length;
        while (inicio < fim) {
            const meio = Math.floor((inicio + fim) / 2);
            if (coordenada(meio, lado) <= posicao) inicio = meio + 1;
            else fim = meio;
        }
        if (inicio === 0) return 0;
        const de = coordenada(inicio - 1, 1 - lado);
        if (inicio === ancoras.length) return de;
        const origem = coordenada(inicio - 1, lado);
        const fracao = (posicao - origem) / (coordenada(inicio, lado) - origem);
        return de + (coordenada(inicio, 1 - lado) - de) * fracao;
    }

    function acompanhar(origem, destino, lado, evento) {
        if (!habilitada || emCurso || ancoras.length === 0 || (!evento.scrollTopChanged && !evento.scrollLeftChanged)) return;
        suspender(() => {
            if (evento.scrollTopChanged) {
                const linha = origem.saveViewState()?.viewState.firstPosition.lineNumber;
                if (linha !== undefined) {
                    const fracao = Math.max(0, Math.min(1, (origem.getScrollTop() - topo(origem, linha)) / altura(origem, linha)));
                    const posicao = mapear(linha - 1 + fracao, lado);
                    const alvo = Math.min(destino.getModel().getLineCount(), Math.floor(posicao) + 1);
                    destino.setScrollTop(topo(destino, alvo) + altura(destino, alvo) * (posicao - alvo + 1));
                }
            }
            if (evento.scrollLeftChanged) destino.setScrollLeft(evento.scrollLeft);
        });
    }

    const topo = (editor, linha) => editor.getTopForLineNumber(linha);
    const altura = (editor, linha) => Math.max(1, editor.getBottomForLineNumber(linha) - topo(editor, linha));
    const padrao = entrando;
    const escutar = () => entrando.onDidScrollChange(evento => acompanhar(entrando, resultado, 0, evento));
    let inscricao = escutar();
    resultado.onDidScrollChange(evento => acompanhar(resultado, entrando, 1, evento));

    return {
        definir(novas) {
            tamanhoInicial = resultado.getModel().getLineCount();
            marcas.set(novas.map(([, r]) => {
                const linha = Math.min(r + 1, tamanhoInicial);
                return { range: new monaco.Range(linha, 1, linha, 1),
                    options: { stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges } };
            }));
            ancoras = novas;
        },
        limpar() {
            ancoras = [];
            marcas.clear();
        },
        suspender,
        habilitar(valor) { habilitada = valor; },
        usarEditor(editor = padrao) {
            if (entrando === editor) return;
            inscricao.dispose();
            entrando = editor;
            inscricao = escutar();
        },
        sincronizar() { acompanhar(resultado, entrando, 1, { scrollTopChanged: true, scrollLeftChanged: true }); },
    };
}
