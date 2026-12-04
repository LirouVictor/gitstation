import { texto } from './localizacao.js';

export function intervaloSelecionado(editor) {
    const selecao = editor.getSelection();
    if (!selecao || selecao.isEmpty()) return null;
    const fim = selecao.endColumn === 1 && selecao.endLineNumber > selecao.startLineNumber
        ? selecao.endLineNumber - 1 : selecao.endLineNumber;
    return [selecao.startLineNumber, fim];
}

export function ligarHistoricoDeLinhas(editor, pedirHistorico) {
    const disponivel = editor.createContextKey('gitstationHistoricoDeLinhas', false);
    editor.addAction({
        id: 'gitstation.historicoDeLinhas',
        label: texto('MonacoHistoricoLinhas', 'Ver histórico das linhas selecionadas'),
        contextMenuGroupId: 'navigation',
        precondition: 'gitstationHistoricoDeLinhas && editorHasSelection && !editorHasMultipleSelections',
        run: () => {
            const intervalo = intervaloSelecionado(editor);
            if (disponivel.get() && intervalo && editor.getSelections()?.length === 1) pedirHistorico(intervalo);
        },
    });
    return disponivel;
}
