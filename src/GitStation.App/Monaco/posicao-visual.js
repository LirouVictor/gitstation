// Uma mesma altura em pixels pode apontar para outra linha depois de quebrar texto ou redimensionar.
export function manterPosicaoVisual(editor, alterar) {
    const modelo = editor?.getModel();
    const vista = modelo && editor.saveViewState()?.viewState;

    alterar();

    if (vista && editor.getModel() === modelo) {
        const { firstPosition, firstPositionDeltaTop } = vista;
        const topo = editor.getTopForPosition(firstPosition.lineNumber, firstPosition.column);
        editor.setScrollTop(topo - firstPositionDeltaTop);
    }
}

export function observarTamanho(area, editor, lado = editor) {
    const observador = new ResizeObserver(() => {
        const { clientWidth: width, clientHeight: height } = area;
        if (width > 0 && height > 0) manterPosicaoVisual(lado, () => editor.layout({ width, height }));
    });
    observador.observe(area);
    editor.onDidDispose(() => observador.disconnect());
}
