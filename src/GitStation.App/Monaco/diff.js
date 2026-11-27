import * as monaco from 'monaco-editor/editor/editor.main.js';
import 'monaco-editor/languages/register.all.js';

self.MonacoEnvironment = {
    getWorker(_module, label) {
        const names = { json: 'json', css: 'css', scss: 'css', less: 'css', html: 'html',
            handlebars: 'html', razor: 'html', javascript: 'ts', typescript: 'ts' };
        return new Worker(new URL((names[label] ?? 'editor') + '.worker.js', import.meta.url), { type: 'module' });
    },
};

const host = window.chrome?.webview;
const field = (id) => document.getElementById(id);
const editor = monaco.editor.createDiffEditor(field('diff'), {
    automaticLayout: true,
    readOnly: true,
    originalEditable: false,
    ignoreTrimWhitespace: false,
    renderMarginRevertIcon: false,
    hideUnchangedRegions: { enabled: true },
    theme: 'vs-dark',
});

function updateOptions() {
    editor.updateOptions({
        renderSideBySide: field('layout').value === 'split',
        diffWordWrap: field('wrap').checked ? 'on' : 'off',
        ignoreTrimWhitespace: field('spaces').checked,
        hideUnchangedRegions: { enabled: field('fold').checked },
    });
    monaco.editor.setTheme(field('theme').value);
    document.body.classList.toggle('light', field('theme').value === 'vs');
}

for (const id of ['layout', 'theme', 'wrap', 'fold', 'spaces']) field(id).addEventListener('change', updateOptions);
let model;
let first = true;
host?.addEventListener('message', ({ data }) => {
    if (first) {
        field('theme').value = data.Claro ? 'vs' : 'vs-dark';
        updateOptions();
        first = false;
    }
    field('status').textContent = data.Mensagem ?? data.Caminho;
    const previous = model;
    model = undefined;
    if (data.Mensagem === null) {
        const path = data.Caminho.split('/').map(encodeURIComponent).join('/');
        const uri = (side) => monaco.Uri.parse('gitstation://diff/' + side + '/' + data.Carga + '/' + path);
        model = {
            original: monaco.editor.createModel(data.Antes, undefined, uri('antes')),
            modified: monaco.editor.createModel(data.Depois, undefined, uri('depois')),
        };
    }
    editor.setModel(model ?? null);
    previous?.original.dispose();
    previous?.modified.dispose();
});
host?.postMessage('pronto');
