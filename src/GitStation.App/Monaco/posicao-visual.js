// Uma mesma altura em pixels pode apontar para outra linha depois de quebrar texto ou redimensionar.
export function manterPosicaoVisual(editor, alterar) {
    const modelo = editor?.getModel();
    const vista = modelo && editor.saveViewState()?.viewState;

    alterar();

    if (vista && editor.getModel() === modelo) restaurarPosicaoVisual(editor, vista, editor.getScrollLeft());
}

export function restaurarPosicaoVisual(editor, vista, esquerda) {
    const { firstPosition, firstPositionDeltaTop } = vista;
    const posicao = editor.getModel().validatePosition(firstPosition);
    const topo = editor.getTopForPosition(posicao.lineNumber, posicao.column);
    editor.setScrollPosition({ scrollTop: Math.max(0, topo - firstPositionDeltaTop), scrollLeft: esquerda });
}

export function observarTamanho(area, editor, lado = editor) {
    const observador = new ResizeObserver(() => {
        const { clientWidth: width, clientHeight: height } = area;
        if (width > 0 && height > 0) manterPosicaoVisual(lado, () => editor.layout({ width, height }));
    });
    observador.observe(area);
    editor.onDidDispose(() => observador.disconnect());
}
