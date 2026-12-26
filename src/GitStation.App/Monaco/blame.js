// Blame: o código num editor só leitura (mesmo tema, fonte e sintaxe do diff) e, à esquerda, uma coluna com um bloco por trecho
// de linhas do mesmo commit: hash curto, autor, data relativa e uma barra na cor da idade (mais quente = mais novo). Passar o
// mouse num bloco mostra a mensagem inteira e realça as linhas dele; clicar pede ao C# o diff do arquivo naquele commit
// (Ctrl+clique: o commit inteiro). A coluna é desenhada só para os blocos visíveis, a cada rolagem.

import { buscarNoEditor, criarEditorDeLeitura } from './arquivo.js';
import { texto } from './localizacao.js';

export function ligarBlame(monaco, enviar, opcoesDoEditor) {
    const raiz = document.getElementById('blame');
    const coluna = document.getElementById('blame-coluna');
    const area = document.getElementById('blame-editor');
    const dica = document.getElementById('blame-dica');
    let editor = null;
    let modelo = null;
    let dados = null;
    let realce = null;
    let sobre = -1;
    let quadro = 0;

    function criar() {
        if (editor) return;
        editor = criarEditorDeLeitura(monaco, area, opcoesDoEditor, { folding: false, contextmenu: false });
        realce = editor.createDecorationsCollection();
        editor.onDidScrollChange(agendar);
        editor.onDidLayoutChange(agendar);
        editor.onDidChangeConfiguration(agendar);
        editor.onDidChangeCursorPosition(agendar);
    }

    const bloco = (i) => dados.blocos[i];
    const commit = (b) => dados.commits[b.c];
    const fundo = (linha) => (editor.getBottomForLineNumber ? editor.getBottomForLineNumber(linha) : editor.getTopForLineNumber(linha + 1));

    function agendar() {
        if (quadro) return;
        quadro = requestAnimationFrame(() => { quadro = 0; desenhar(); });
    }

    // Só os blocos que aparecem: arquivo com milhares de linhas tem centenas de blocos.
    function desenhar() {
        if (!editor || !dados) return;
        const topo = editor.getScrollTop();
        const altura = editor.getLayoutInfo().height;
        const altLinha = editor.getOption(monaco.editor.EditorOption.lineHeight);
        const cursor = editor.getPosition()?.lineNumber ?? 0;
        const visiveis = [];
        for (let i = primeiroVisivel(topo); i < dados.blocos.length; i++) {
            const b = bloco(i);
            const y = editor.getTopForLineNumber(b.i) - topo;
            if (y > altura) break;
            const h = fundo(b.f) - topo - y;
            const c = commit(b);
            const div = document.createElement('div');
            div.className = 'gs-bloco' + (cursor >= b.i && cursor <= b.f ? ' atual' : '') + (i === sobre ? ' sobre' : '');
            div.dataset.i = i;
            div.style.top = `${y}px`;
            div.style.height = `${h}px`;
            div.style.setProperty('--idade', `${Math.round((1 - c.idade) * 100)}%`);
            // O texto vai só na primeira linha do bloco; blocos seguidos do mesmo commit separados por outro mostram de novo.
            div.innerHTML = '<span class="cor"></span><span class="hash"></span><span class="autor"></span><span class="quando"></span>';
            div.children[1].textContent = c.curto;
            div.children[2].textContent = c.autor;
            div.children[3].textContent = c.relativa;
            div.style.lineHeight = `${altLinha}px`;
            visiveis.push(div);
        }
        coluna.replaceChildren(...visiveis);
    }

    function primeiroVisivel(topo) {
        let inicio = 0;
        let fim = dados.blocos.length - 1;
        while (inicio < fim) {
            const meio = (inicio + fim) >> 1;
            if (fundo(bloco(meio).f) <= topo) inicio = meio + 1;
            else fim = meio;
        }
        return inicio;
    }

    function mostrarDica(i, x, y) {
        const c = commit(bloco(i));
        dica.replaceChildren();
        const titulo = document.createElement('div');
        titulo.className = 'titulo';
        titulo.textContent = `${c.curto}  ·  ${c.autor}`;
        const quando = document.createElement('div');
        quando.className = 'quando';
        quando.textContent = `${c.data}  (${c.relativa})${c.email ? '  ·  ' + c.email : ''}`;
        const mensagem = document.createElement('div');
        mensagem.className = 'mensagem';
        mensagem.textContent = c.mensagem;
        const acao = document.createElement('div');
        acao.className = 'acao';
        acao.textContent = texto('MonacoAcaoBlame', 'Clique: diff deste arquivo no commit  ·  Ctrl+clique: o commit inteiro');
        dica.append(titulo, quando, mensagem, acao);
        dica.style.display = 'block';
        const maxY = window.innerHeight - dica.offsetHeight - 8;
        dica.style.left = `${Math.min(x + 14, window.innerWidth - dica.offsetWidth - 8)}px`;
        dica.style.top = `${Math.max(8, Math.min(y + 12, maxY))}px`;
    }

    function esconderDica() {
        dica.style.display = 'none';
    }

    function realcar(i) {
        if (i === sobre) return;
        sobre = i;
        const b = i >= 0 ? bloco(i) : null;
        realce?.set(b ? [{ range: new monaco.Range(b.i, 1, b.f, 1), options: { isWholeLine: true, className: 'gs-blame-realce' } }] : []);
        for (const div of coluna.children) div.classList.toggle('sobre', Number(div.dataset.i) === i);
    }

    coluna.addEventListener('mousemove', (e) => {
        const div = e.target.closest('.gs-bloco');
        if (!div) { realcar(-1); esconderDica(); return; }
        realcar(Number(div.dataset.i));
        mostrarDica(Number(div.dataset.i), e.clientX, e.clientY);
    });
    coluna.addEventListener('mouseleave', () => { realcar(-1); esconderDica(); });
    coluna.addEventListener('click', (e) => {
        const div = e.target.closest('.gs-bloco');
        if (!div) return;
        const c = commit(bloco(Number(div.dataset.i)));
        enviar({ tipo: 'blameCommit', hash: c.hash, caminho: c.caminho, todos: e.ctrlKey });
    });
    // A roda sobre a coluna rola o código, como no VS Code.
    coluna.addEventListener('wheel', (e) => {
        if (!editor) return;
        e.preventDefault();
        editor.setScrollTop(editor.getScrollTop() + e.deltaY);
    }, { passive: false });

    return {
        mostrar(novos, uri) {
            criar();
            document.body.classList.add('blame');
            raiz.setAttribute('aria-label', texto('MonacoBlameDe', 'Blame de {0}', novos.caminho));
            const anterior = modelo;
            dados = novos;
            sobre = -1;
            modelo = monaco.editor.createModel(novos.texto, undefined, uri);
            editor.setModel(modelo);
            anterior?.dispose();
            editor.layout();
            if (novos.linha > 0) {
                editor.setPosition({ lineNumber: novos.linha, column: 1 });
                editor.revealLineInCenter(novos.linha);
            }
            desenhar();
            enviar({ tipo: 'blameCarregado', blocos: novos.blocos.length });
        },
        opcoes(opcoes) {
            manterPosicaoVisual(editor, () => editor?.updateOptions(opcoes));
            agendar();
        },
        ativo: () => document.body.classList.contains('blame'),
        focar: () => editor?.focus(),
        buscar: () => buscarNoEditor(editor),
        // Testes: o que a coluna desenhou.
        blocosNaTela: () => [...coluna.children].map((d) => ({ hash: d.children[1].textContent, autor: d.children[2].textContent, top: parseFloat(d.style.top), altura: parseFloat(d.style.height) })),
    };
}
import { manterPosicaoVisual } from './posicao-visual.js';
