import { manterPosicaoVisual, observarTamanho } from './posicao-visual.js';
import { ligarHistoricoDeLinhas } from './historico-de-linhas.js';
import { texto as traduzir } from './localizacao.js';

export function criarEditorDeLeitura(monaco, area, comuns, opcoes = {}) {
    const editor = monaco.editor.create(area, {
        ...comuns,
        model: null,
        readOnly: true,
        domReadOnly: true,
        glyphMargin: false,
        lineDecorationsWidth: 6,
        renderLineHighlight: 'line',
        scrollbar: { ...comuns.scrollbar, alwaysConsumeMouseWheel: false },
        ...opcoes,
    });
    observarTamanho(area, editor);
    return editor;
}

export function buscarNoEditor(editor) {
    if (!editor?.getModel()) return;
    editor.focus();
    editor.getAction('editor.actions.findWithArgs')?.run();
}

export function ligarArquivo(monaco, comuns, pedirHistorico) {
    const area = document.getElementById('arquivo');
    let editor;
    let carga;

    function limparModelo() {
        const anterior = editor?.getModel();
        editor?.setModel(null);
        anterior?.dispose();
    }

    return {
        mostrar({ caminho, texto, carga: cargaDoArquivo }, uri) {
            document.body.classList.add('arquivo');
            if (!editor) {
                editor = criarEditorDeLeitura(monaco, area, comuns);
                ligarHistoricoDeLinhas(editor, intervalo => pedirHistorico(carga, intervalo)).set(true);
            }
            limparModelo();
            carga = cargaDoArquivo;
            editor.updateOptions({ ariaLabel: traduzir('MonacoSomenteLeitura', '{0} (somente leitura)', caminho) });
            editor.setModel(monaco.editor.createModel(texto, undefined, uri));
            editor.layout();
        },
        limpar() {
            limparModelo();
            document.body.classList.remove('arquivo');
        },
        ativo: () => !!editor?.getModel(),
        opcoes: (opcoes) => manterPosicaoVisual(editor, () => editor?.updateOptions(opcoes)),
        focar: () => editor?.focus(),
        buscar: () => buscarNoEditor(editor),
    };
}
