import { alinharComparacao, mudancasDoLado } from './alinhamento-conflito.js';
import { criarEtiquetas } from './etiquetas-conflito.js';
import { texto } from './localizacao.js';
import { observarTamanho } from './posicao-visual.js';

export function criarComparacaoComBase(monaco, opcoes, aoFocar, aoClicar) {
    const raiz = document.getElementById('comparacao-base');
    let editores = [];
    let anotacoes = [];
    let realces = [];
    let zonas = [[], [], []];
    let linhas = [];
    let fonteBase;
    let ativo = false;
    let rolando = false;

    function criarEditores() {
        const nomes = [
            texto('MonacoLadoAtual', 'Minha branch'),
            texto('MonacoLadoBase', 'Base'),
            texto('MonacoLadoEntrando', 'Commit recebido'),
        ];
        editores = Array.from(raiz.children, (area, i) => {
            const editor = monaco.editor.create(area, {
                ...opcoes, model: null, ariaLabel: nomes[i], readOnly: true, wordWrap: 'off', folding: false,
                lineNumbersMinChars: 3, renderLineHighlight: 'none', scrollBeyondLastColumn: 0,
                scrollbar: { ...opcoes.scrollbar, vertical: i < 2 ? 'hidden' : 'auto' },
            });
            observarTamanho(area, editor);
            aoFocar(editor);
            editor.onDidScrollChange(e => sincronizar(editor, e));
            editor.onMouseDown(e => { if (i !== 1) aoClicar(e.target.position?.lineNumber ?? 0, i === 0 ? 'atual' : 'entrando'); });
            return editor;
        });
        anotacoes = editores.map(editor => criarEtiquetas(monaco, editor));
        realces = editores.map(editor => editor.createDecorationsCollection());
    }

    function sincronizar(origem, evento) {
        if (rolando || !ativo || !evento.scrollTopChanged) return;
        rolando = true;
        try {
            for (const editor of editores)
                if (editor !== origem) editor.setScrollTop(evento.scrollTop, monaco.editor.ScrollType.Immediate);
        } finally { rolando = false; }
    }

    const faixa = (inicio, fim) => new monaco.Range(inicio, 1, fim, 1);
    const decoracoes = (trechos, classe) => trechos.map(({ inicio, fim }) => ({
        range: faixa(inicio, fim), options: { isWholeLine: true, className: classe },
    }));

    function atualizarColuna(editor, indice, visiveis) {
        const lacunas = new Map();
        const ocultas = [];
        let anterior = 0;
        let ocultando = 0;
        for (let i = 0; i < linhas.length; i++) {
            const linha = linhas[i][indice];
            if (!linha) {
                if (visiveis[i]) lacunas.set(anterior, (lacunas.get(anterior) ?? 0) + 1);
                continue;
            }
            if (visiveis[i]) {
                if (ocultando) ocultas.push(faixa(ocultando, anterior));
                ocultando = 0;
            } else if (!ocultando) ocultando = linha;
            anterior = linha;
        }
        if (ocultando) ocultas.push(faixa(ocultando, anterior));
        editor.setHiddenAreas(ocultas, 'gitstation-comparacao-base');
        editor.changeViewZones(acessor => {
            zonas[indice].forEach(id => acessor.removeZone(id));
            zonas[indice] = [];
            for (const [linha, altura] of lacunas) {
                const elemento = document.createElement('div');
                elemento.className = 'gs-base-lacuna';
                zonas[indice].push(acessor.addZone({ afterLineNumber: linha, heightInLines: altura,
                    showInHiddenAreas: true, domNode: elemento }));
            }
        });
    }

    function visibilidade(comparacao, recolher, soConflitos, conflitos) {
        const visiveis = new Uint8Array(linhas.length);
        if (!recolher && !soConflitos) return visiveis.fill(1);
        const modelos = editores.map(e => e.getModel());
        const deConflito = [new Uint8Array(comparacao.tamanhos[0] + 1), new Uint8Array(comparacao.tamanhos[2] + 1)];
        for (const c of conflitos) {
            if (c.atualIni >= 0) deConflito[0].fill(1, c.atualIni + 1, c.atualIni + Math.max(1, c.atualLen) + 1);
            if (c.entrandoIni >= 0) deConflito[1].fill(1, c.entrandoIni + 1, c.entrandoIni + Math.max(1, c.entrandoLen) + 1);
        }
        for (let i = 0; i < linhas.length; i++) {
            const [atual, base, entrando] = linhas[i];
            const conflito = deConflito[0][atual] || deConflito[1][entrando];
            const textoBase = base && modelos[1].getLineContent(base);
            const mudou = !atual || !base || !entrando || modelos[0].getLineContent(atual) !== textoBase || modelos[2].getLineContent(entrando) !== textoBase;
            if (conflito || (!soConflitos && mudou)) visiveis.fill(1, Math.max(0, i - 3), i + 4);
        }
        if (!visiveis.includes(1)) visiveis.fill(1, 0, 3);
        return visiveis;
    }

    return {
        ativa: () => ativo,
        editores: () => editores,
        modeloBase: () => fonteBase,
        mostrar(comparacao, modelos, uri) {
            if (!editores.length) criarEditores();
            ativo = true;
            fonteBase = monaco.editor.createModel(comparacao.texto, modelos.original.getLanguageId(), uri);
            linhas = alinharComparacao(comparacao);
            [modelos.original, fonteBase, modelos.modified].forEach((m, i) => editores[i].setModel(m));
            realces[0].set(decoracoes(mudancasDoLado(comparacao.atual), 'gs-diff-alterado'));
            realces[2].set(decoracoes(mudancasDoLado(comparacao.entrando), 'gs-diff-adicionado'));
            realces[1].set(decoracoes(comparacao.entrando.filter(b => b.aLen).map(b => ({
                inicio: b.aIni + 1, fim: b.aIni + b.aLen,
            })), 'gs-diff-removido'));
        },
        filtrar(comparacao, recolher, soConflitos, conflitos) {
            if (!ativo) return;
            rolando = true;
            try {
                const visiveis = visibilidade(comparacao, recolher, soConflitos, conflitos);
                editores.forEach((editor, i) => atualizarColuna(editor, i, visiveis));
            } finally { rolando = false; }
            sincronizar(editores[2], { scrollTopChanged: true, scrollTop: editores[2].getScrollTop() });
        },
        etiquetas(classificacao) {
            if (!ativo) return;
            anotacoes[1](classificacao?.base ?? []);
            anotacoes[2](classificacao?.recebido ?? []);
        },
        fonte(opcoes) {
            for (const editor of editores) editor.updateOptions({ ...opcoes, wordWrap: 'off' });
        },
        limpar() {
            if (!ativo) return;
            ativo = false;
            editores.forEach((editor, i) => {
                anotacoes[i]([]);
                realces[i].clear();
                editor.setHiddenAreas([], 'gitstation-comparacao-base');
                editor.changeViewZones(acessor => zonas[i].forEach(id => acessor.removeZone(id)));
                editor.setModel(null);
            });
            zonas = [[], [], []];
            fonteBase.dispose();
            fonteBase = null;
            linhas = [];
        },
    };
}
