export function criarAlvoDaNavegacao(editor) {
    const decoracao = editor.createDecorationsCollection();

    return (linha, conflito = false) => {
        const modelo = editor.getModel();
        if (!modelo || linha == null) {
            decoracao.clear();
            return;
        }
        const range = modelo.validateRange({
            startLineNumber: linha, startColumn: 1, endLineNumber: linha, endColumn: 1,
        });
        const classe = conflito ? 'gs-alvo-conflito' : 'gs-alvo-mudanca';
        decoracao.set([{
            range,
            options: {
                isWholeLine: true,
                zIndex: 20,
                className: `gs-alvo-linha ${classe}`,
                lineNumberClassName: `gs-alvo-numero ${classe}`,
            },
        }]);
    };
}
