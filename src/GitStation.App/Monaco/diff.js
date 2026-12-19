// Ponte do diff Monaco com o GitStation (WebView2). O C# manda {tipo: ...} e recebe {tipo: ...}: ver PainelMonaco.Ponte.cs.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import './contribuicoes.js';
import { diffSvn } from './diff-svn.js';
import './linguagens.js';
import { ligarConflito } from './conflito.js';
import { ligarBlame } from './blame.js';
import { buscarNoEditor, ligarArquivo } from './arquivo.js';
import { manterPosicaoVisual, observarTamanho, restaurarPosicaoVisual } from './posicao-visual.js';
import { criarNavegacaoDeOcorrencias } from './ocorrencias-do-diff.js';
import { criarAlvoDaNavegacao } from './alvo-da-navegacao.js';
import { localizarPagina } from './localizacao.js';
import { intervaloSelecionado, ligarHistoricoDeLinhas } from './historico-de-linhas.js';
import { OverviewRulerFeature } from './node_modules/monaco-editor/esm/vs/editor/browser/widget/diffEditor/features/overviewRulerFeature.js';

// Um só scroll à direita: a régua de alterações do diff (5 px de remoções + 5 px de inserções) também é a barra de rolagem
// (arrastar, clicar e a roda passam para o editor da direita). Os dois editores escondem a barra vertical própria; a rolagem
// do lado a lado é sincronizada. O Monaco não tem opção para a largura da régua: ela é este campo estático (padrão 15 + 15),
// lido ao criar o editor.
OverviewRulerFeature.ONE_OVERVIEW_WIDTH = 5;
OverviewRulerFeature.ENTIRE_DIFF_OVERVIEW_WIDTH = 10;

self.MonacoEnvironment = {
    // Só o worker do editor. Os serviços de linguagem (TypeScript, JSON, CSS, HTML) ficam de fora.
    getWorker: () => new Worker(new URL('editor.worker.js', import.meta.url), { type: 'module' }),
};

const host = window.chrome?.webview;
const enviar = (mensagem) => host?.postMessage(mensagem);
const raiz = document.getElementById('diff');
localizarPagina();

// Comum ao diff e ao resultado do conflito: colchetes coloridos (cores do tema), palavras iguais realçadas e barras finas.
const comuns = {
    scrollBeyondLastLine: false,
    minimap: { enabled: false },
    fontFamily: 'Cascadia Mono, Consolas, monospace',
    fontSize: 13,
    unicodeHighlight: { ambiguousCharacters: false },
    bracketPairColorization: { enabled: true, independentColorPoolPerBracketType: false },
    matchBrackets: 'always',
    occurrencesHighlight: 'singleFile',
    selectionHighlight: true,
    overviewRulerBorder: false,
    scrollbar: { verticalScrollbarSize: 10, horizontalScrollbarSize: 10, useShadows: false, verticalHasArrows: false },
};

let editor;
let conflito;
const blame = ligarBlame(monaco, enviar, comuns);
const arquivo = ligarArquivo(monaco, comuns, (carga, intervalo) => enviar({ tipo: 'historicoDeLinhas', carga, intervalo }));
let modelos;
let carga = 0;
let mudancas = [];
let atual = -1;
let sujo = false;
let textoSalvo = '';
let buscaNoDiff;
let alvoOriginal, alvoModificado;
let duasColunas = true;
let editorComFoco;
let historicoEsq, historicoDir;
let linhasIniciais;
const vistas = new Map();
let chaveDaVista;
let vistaPendente;
let restaurouVista = false;
let fonteDoTema = { familia: comuns.fontFamily, tamanho: comuns.fontSize, ligaduras: false, minimo: 9, maximo: 24 };
let zoom = 0;
const passosDeZoom = new Map([['+', 1], ['=', 1], ['-', -1], ['_', -1], ['0', 0]]);

function criarDiff() {
    if (editor) return;
    editor = monaco.editor.createDiffEditor(raiz, {
        ...comuns,
        scrollbar: { ...comuns.scrollbar, vertical: 'hidden', verticalScrollbarSize: 0 },
        overviewRulerLanes: 0,
        hideCursorInOverviewRuler: true,
        originalEditable: false,
        readOnly: true,
        renderMarginRevertIcon: false,
        diffCodeLens: true,
        renderOverviewRuler: true,
        ignoreTrimWhitespace: true,
        hideUnchangedRegions: { enabled: true, contextLineCount: 3, minimumLineCount: 3, revealLineCount: 20 },
        experimental: { showMoves: true, showEmptyDecorations: true },
        maxComputationTime: 0,
        maxFileSize: 100,
        accessibilityVerbose: true,
    });
    observarTamanho(raiz, editor, editor.getModifiedEditor());
    buscaNoDiff = criarNavegacaoDeOcorrencias(monaco, editor);
    alvoOriginal = criarAlvoDaNavegacao(editor.getOriginalEditor());
    alvoModificado = criarAlvoDaNavegacao(editor.getModifiedEditor());
    historicoEsq = ligarHistoricoDeLinhas(editor.getOriginalEditor(), intervalo => enviar({ tipo: 'historicoDeLinhas', carga, intervalo, lado: 'esq' }));
    historicoDir = ligarHistoricoDeLinhas(editor.getModifiedEditor(), intervalo => enviar({ tipo: 'historicoDeLinhas', carga, intervalo, lado: 'dir' }));
    conflito = ligarConflito(monaco, editor, enviar, comuns, lembrarFoco);
    ligarEventosDoDiff();
}

function lembrarFoco(lado) {
    lado.onDidFocusEditorWidget(() => { editorComFoco = lado; });
}

function buscarNoConteudo() {
    if (blame.ativo()) return blame.buscar();
    if (arquivo.ativo()) return arquivo.buscar();
    if (!modelos) return;
    const original = editor.getOriginalEditor();
    const modificado = editor.getModifiedEditor();
    const resultado = conflito?.editorDoResultado();
    if (conflito?.soResultado()) return buscarNoEditor(resultado);
    const comparacao = conflito?.editoresDeComparacao() ?? [modificado, ...(duasColunas ? [original] : [])];
    const ladosVisiveis = resultado ? [...comparacao, resultado] : comparacao;
    buscarNoEditor(ladosVisiveis.includes(editorComFoco) ? editorComFoco : resultado ?? modificado);
}

// O tema vem pronto do C# (TemasDoEditor + MontadorDoTemaMonaco): regras de token, cores do editor e variáveis de CSS.
function definirTema({ base, fundo, regras, cores, css }) {
    for (const [nome, valor] of Object.entries(css)) document.body.style.setProperty(nome, valor);
    monaco.editor.defineTheme('gitstation', { base, inherit: true, rules: regras, colors: cores });
    monaco.editor.setTheme('gitstation');
    document.body.style.background = fundo;
}

// Fonte escolhida na Personalização (família com alternativas em CSS, tamanho em px, ligaduras). Vale para os dois lados
// do diff e para o resultado do conflito; remeasureFonts refaz as larguras guardadas da fonte anterior.
function aplicarFonte() {
    const { familia, tamanho, ligaduras, minimo, maximo } = fonteDoTema;
    const fonte = { fontFamily: familia, fontSize: Math.max(minimo, Math.min(maximo, tamanho + zoom)), fontLigatures: ligaduras };
    document.body.style.setProperty('--fonte-codigo', familia);
    Object.assign(comuns, fonte);
    manterPosicaoVisual(editor?.getModifiedEditor(), () => {
        editor?.getOriginalEditor().updateOptions(fonte);
        editor?.getModifiedEditor().updateOptions(fonte);
        monaco.editor.remeasureFonts();
    });
    conflito?.opcoes(fonte);
    blame.opcoes(fonte);
    arquivo.opcoes(fonte);
}

function alterarZoom(passo) {
    const { tamanho, minimo, maximo } = fonteDoTema;
    const novo = passo === 0 ? 0 : Math.max(minimo, Math.min(maximo, comuns.fontSize + passo)) - tamanho;
    if (novo === zoom) return;
    zoom = novo;
    aplicarFonte();
}

function opcoes({ recolher, ignorarEspacos, umaColuna, quebrar, soConflitos = false, mostrarPaineis = true }) {
    criarDiff();
    duasColunas = !umaColuna;
    manterPosicaoVisual(editor.getModifiedEditor(), () => editor.updateOptions({
        hideUnchangedRegions: { enabled: recolher && !soConflitos },
        ignoreTrimWhitespace: ignorarEspacos,
        renderSideBySide: duasColunas,
        useInlineViewWhenSpaceIsLimited: false,
        diffWordWrap: quebrar ? 'on' : 'off',
        wordWrap: quebrar ? 'on' : 'off',
    }));
    conflito.opcoes({ wordWrap: quebrar ? 'on' : 'off' });
    conflito.filtrar(soConflitos);
    conflito.exibirPaineis(mostrarPaineis);
    conflito.recolherIguais(recolher);
}

function mostrar(dados, usarSvn = true) {
    criarDiff();
    conflito.limpar();
    guardarVista();
    const anteriores = modelos;
    carga = dados.carga;
    chaveDaVista = dados.chaveDaVista;
    vistaPendente = vistas.get(chaveDaVista);
    restaurouVista = false;
    historicoEsq.set(!!dados.historicoEsquerda);
    historicoDir.set(!!dados.historicoDireita);
    linhasIniciais = dados.linhasIniciais;
    buscaNoDiff.redefinir(dados.textoParaRealcar);
    const caminho = dados.caminho.split('/').map(encodeURIComponent).join('/');
    const uri = (lado) => monaco.Uri.parse(`gitstation://diff/${lado}/${dados.carga}/${caminho}`);
    modelos = {
        original: monaco.editor.createModel(dados.antes, undefined, uri('antes')),
        modified: monaco.editor.createModel(dados.depois, undefined, uri('depois')),
    };
    const fim = dados.crlf ? monaco.editor.EndOfLineSequence.CRLF : monaco.editor.EndOfLineSequence.LF;
    modelos.original.setEOL(fim);
    modelos.modified.setEOL(fim);
    atual = -1;
    mudancas = [];
    if (usarSvn) diffSvn.marcar(modelos.original, dados.carga);
    editor.setModel(modelos);
    editor.getModifiedEditor().updateOptions({ readOnly: !dados.editavel });
    textoSalvo = modelos.modified.getValue();
    sujo = false;
    anteriores?.original.dispose();
    anteriores?.modified.dispose();
}

// O editor usa LF. O Core devolve o fim de linha original ao gravar.
function mostrarConflito(dados) {
    // Em cima: o atual à esquerda e o que vem à direita, como no diff (antes | depois), só leitura. Embaixo: o resultado.
    mostrar({ carga: dados.carga, caminho: dados.caminho, antes: dados.atual, depois: dados.entrando, crlf: false, editavel: false }, false);
    const caminho = dados.caminho.split('/').map(encodeURIComponent).join('/');
    conflito.mostrar(dados, monaco.Uri.parse(`gitstation://diff/resultado/${dados.carga}/${caminho}`));
}
// Blame: o editor do diff fica escondido e a página mostra o editor do blame (blame.js) com a coluna de commits.
function mostrarBlame(dados) {
    const caminho = dados.caminho.split('/').map(encodeURIComponent).join('/');
    blame.mostrar(dados, monaco.Uri.parse(`gitstation://blame/${dados.carga}/${caminho}`));
}

function limpar() {
    if (!editor) return;
    conflito.limpar();
    guardarVista();
    chaveDaVista = vistaPendente = undefined;
    const anteriores = modelos;
    modelos = undefined;
    mudancas = [];
    atual = -1;
    textoSalvo = '';
    sujo = false;
    buscaNoDiff.redefinir();
    linhasIniciais = null;
    editorComFoco = null;
    editor.setModel(null);
    anteriores?.original.dispose();
    anteriores?.modified.dispose();
}

function guardarVista() {
    if (!chaveDaVista || !modelos || vistaPendente) return;
    const lado = editor.getModifiedEditor();
    const vista = lado.saveViewState()?.viewState;
    if (!vista) return;
    vistas.delete(chaveDaVista);
    vistas.set(chaveDaVista, { vista, esquerda: lado.getScrollLeft() });
    if (vistas.size > 64) vistas.delete(vistas.keys().next().value);
}

function navegar(passo) {
    if (conflito?.ativo()) {
        conflito.navegar(passo);
        return;
    }
    if (mudancas.length === 0) return;
    const linha = editor.getModifiedEditor().getPosition()?.lineNumber ?? 0;
    if (!mudancas[atual] || !dentro(mudancas[atual], linha)) {
        atual = passo > 0 ? mudancas.findIndex((m) => inicio(m) > linha) : findLastIndex(mudancas, (m) => inicio(m) < linha);
        if (atual < 0) atual = passo > 0 ? 0 : mudancas.length - 1;
    } else {
        atual = (atual + passo + mudancas.length) % mudancas.length;
    }
    revelar(atual);
}

const inicio = (m) => Math.max(1, m.modifiedStartLineNumber);
const fimDe = (m) => Math.max(inicio(m), m.modifiedEndLineNumber || m.modifiedStartLineNumber);
const dentro = (m, linha) => linha >= inicio(m) && linha <= fimDe(m);
const findLastIndex = (lista, teste) => { for (let i = lista.length - 1; i >= 0; i--) if (teste(lista[i])) return i; return -1; };

function revelar(indice) {
    const m = mudancas[indice];
    const lado = editor.getModifiedEditor();
    lado.setPosition({ lineNumber: inicio(m), column: 1 });
    lado.revealLinesInCenterIfOutsideViewport(inicio(m), fimDe(m));
    marcarMudanca(m);
    enviar({ tipo: 'mudancaAtual', indice, total: mudancas.length });
}

function marcarMudanca(m) {
    // Em remoções sem linha no lado modificado, marque a âncora do trecho removido.
    alvoModificado(m ? inicio(m) : null);
    alvoOriginal(duasColunas && m?.originalEndLineNumber ? m.originalStartLineNumber : null);
}

function publicarOcorrencias() {
    const estado = buscaNoDiff.estado();
    if (estado) enviar({ tipo: 'ocorrenciaBusca', carga, ...estado });
}

function revelarOcorrencia(alvo) {
    atual = alvo.mudanca;
    const lado = alvo.lado.editor;
    // Em uma coluna o Monaco desenha o texto removido fora do editor original.
    if (alvo.original && !duasColunas) {
        revelar(atual);
        return;
    }
    if (alvo.original) editor.getModifiedEditor().setPosition({ lineNumber: inicio(mudancas[atual]), column: 1 });
    lado.setPosition(alvo.faixa.getStartPosition());
    lado.revealRangeInCenterIfOutsideViewport(alvo.faixa);
    marcarMudanca(mudancas[atual]);
    enviar({ tipo: 'mudancaAtual', indice: atual, total: mudancas.length });
}

function navegarOcorrencia(passo) {
    const alvo = buscaNoDiff?.mover(passo);
    if (!alvo) return;
    revelarOcorrencia(alvo);
    publicarOcorrencias();
}

function revelarLinhasDoHistorico() {
    const { anterior, posterior } = linhasIniciais;
    linhasIniciais = null;
    const original = posterior == null;
    const linha = posterior ?? anterior;
    const indice = mudancas.findIndex(m => original
        ? linha >= m.originalStartLineNumber && linha <= m.originalEndLineNumber
        : dentro(m, linha));
    if (indice < 0) return false;
    atual = indice;
    revelar(atual);
    if (!original || duasColunas) {
        const lado = original ? editor.getOriginalEditor() : editor.getModifiedEditor();
        lado.setPosition({ lineNumber: linha, column: 1 });
        lado.revealLineInCenterIfOutsideViewport(linha);
    }
    return true;
}

function diferencasAtualizadas() {
    conflito.diferencasAtualizadas();
    const lista = editor.getLineChanges() ?? [];
    mudancas = lista;
    if (!conflito.ativo()) marcarMudanca(lista[atual]);
    enviar({
        tipo: 'carregado',
        carga,
        mudancas: lista.map((m) => ({
            eIni: m.originalStartLineNumber, eFim: m.originalEndLineNumber,
            dIni: m.modifiedStartLineNumber, dFim: m.modifiedEndLineNumber,
        })),
    });
    const primeiraOcorrencia = buscaNoDiff.atualizar(lista);
    publicarOcorrencias();
    if (vistaPendente && modelos && !primeiraOcorrencia && !linhasIniciais) {
        const lado = editor.getModifiedEditor();
        restaurarPosicaoVisual(lado, vistaPendente.vista, vistaPendente.esquerda);
        vistaPendente = undefined;
        restaurouVista = true;
        return;
    }
    vistaPendente = undefined;
    if (primeiraOcorrencia) revelarOcorrencia(primeiraOcorrencia);
    else if (lista.length > 0 && linhasIniciais && revelarLinhasDoHistorico()) return;
    else if (!restaurouVista && atual < 0 && lista.length > 0 && !conflito.ativo()) {
        atual = 0;
        revelar(0);
    }
}

function mudouTexto() {
    if (conflito.ativo()) return;
    const agora = modelos?.modified.getValue() !== textoSalvo;
    if (agora !== sujo) enviar({ tipo: 'alterado', sujo: (sujo = agora) });
}

function ligarEventosDoDiff() {
    editor.onDidUpdateDiff(diferencasAtualizadas);
    for (const [nome, lado] of [['esq', editor.getOriginalEditor()], ['dir', editor.getModifiedEditor()]]) {
        lembrarFoco(lado);
        lado.onDidChangeCursorSelection(() => enviar({
            tipo: 'selecao', lado: nome, linha: lado.getPosition()?.lineNumber ?? 1, intervalo: intervaloSelecionado(lado),
        }));
    }
    editor.getModifiedEditor().onDidChangeModelContent(mudouTexto);
}

// Atalhos da janela: o WebView fica com o teclado, então devolve ao WPF o que é do GitStation.
window.addEventListener('keydown', (e) => {
    const passo = e.ctrlKey && !e.altKey ? passosDeZoom.get(e.key) : undefined;
    if (passo !== undefined) {
        e.preventDefault();
        e.stopPropagation();
        alterarZoom(passo);
        return;
    }
    let tecla = null;
    const ctrl = e.ctrlKey && !e.altKey && !e.shiftKey;
    if (ctrl && e.key.toLowerCase() === 'a') {
        const codigo = monaco.editor.getEditors().find(lado => lado.hasTextFocus());
        const modelo = codigo?.getModel();
        // Campos do próprio Monaco, como o de busca, conservam a seleção nativa do campo.
        if (modelo) {
            e.preventDefault();
            e.stopPropagation();
            codigo.setSelection(modelo.getFullModelRange());
        }
        return;
    }
    if (ctrl && e.key.toLowerCase() === 'f') tecla = 'BuscarNoConteudo';
    else if (ctrl && arquivo.ativo() && e.key.toLowerCase() === 'p') tecla = 'BuscarArquivo';
    else if (e.key === 'F7') tecla = e.shiftKey ? 'F7Anterior' : 'F7';
    else if (e.key === 'F5') tecla = 'F5';
    else if (e.ctrlKey && e.key === 'PageDown') tecla = 'ProximoArquivo';
    else if (e.ctrlKey && e.key === 'PageUp') tecla = 'ArquivoAnterior';
    else if (e.ctrlKey && !e.shiftKey && (e.key === 's' || e.key === 'S')) tecla = 'Salvar';
    else if (e.altKey && e.key === 'ArrowDown') tecla = 'F7';
    else if (e.altKey && e.key === 'ArrowUp') tecla = 'F7Anterior';
    else if (e.altKey && conflito?.ativo() && ['1', '2', '3'].includes(e.key)) tecla = 'Escolher' + e.key;
    if (!tecla) return;
    e.preventDefault();
    e.stopPropagation();
    if (tecla === 'F7') navegar(1);
    else if (tecla === 'F7Anterior') navegar(-1);
    else if (tecla === 'BuscarNoConteudo') buscarNoConteudo();
    else if (tecla.startsWith('Escolher')) conflito.escolherNoAtual({ 1: 'atual', 2: 'entrando', 3: 'atualDepois' }[tecla.at(-1)]);
    else enviar({ tipo: 'tecla', tecla });
}, true);

window.addEventListener('wheel', (e) => {
    if (!e.ctrlKey || e.altKey || !e.deltaY || !e.target.closest('#diff, #resultado, #blame, #arquivo')) return;
    e.preventDefault();
    e.stopPropagation();
    alterarZoom(-Math.sign(e.deltaY));
}, { capture: true, passive: false });

host?.addEventListener('message', ({ data: mensagem }) => {
    const { tipo, dados } = mensagem;
    switch (tipo) {
        case 'tema': definirTema(dados); break;
        case 'fonte': fonteDoTema = dados; aplicarFonte(); break;
        case 'opcoes': opcoes(dados); break;
        case 'mostrar': mostrar(dados); break;
        case 'diffSvn': diffSvn.receber(dados); break;
        case 'conflito': mostrarConflito(dados); break;
        case 'origensConflito': conflito?.origens(dados); break;
        case 'baseConflito': conflito?.receberBase(dados); break;
        case 'exibirBaseConflito': conflito?.exibirBase(dados); break;
        case 'blame': mostrarBlame(dados); break;
        case 'arquivo': {
            const caminho = dados.caminho.split('/').map(encodeURIComponent).join('/');
            arquivo.mostrar(dados, monaco.Uri.parse(`gitstation://arquivo/${dados.carga}/${caminho}`));
            break;
        }
        case 'limparArquivo': arquivo.limpar(); break;
        case 'buscarNoConteudo': buscarNoConteudo(); break;
        case 'zoom': alterarZoom(dados.passo); break;
        case 'desfazer': conflito?.editar('undo'); break;
        case 'refazer': conflito?.editar('redo'); break;
        case 'escolher': conflito?.escolherNoAtual(dados.escolha); break;
        case 'limpar': limpar(); break;
        case 'navegar': navegar(dados.passo); break;
        case 'navegarMudanca': conflito?.navegarMudanca(dados.passo); break;
        case 'navegarOcorrencia': navegarOcorrencia(dados.passo); break;
        case 'salvo': conflito?.salvo(); textoSalvo = modelos?.modified.getValue() ?? ''; sujo = false; enviar({ tipo: 'alterado', sujo: false }); break;
        case 'pedirTexto': enviar({ tipo: 'texto', pedido: dados.pedido, texto: conflito?.ativo() ? conflito.texto() : modelos?.modified.getValue() ?? '' }); break;
        case 'focar': if (arquivo.ativo()) arquivo.focar(); else if (blame.ativo()) blame.focar(); else editor?.getModifiedEditor().focus(); break;
    }
});
enviar({ tipo: 'pronto' });
