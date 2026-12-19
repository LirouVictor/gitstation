// Conflito em três painéis, como no TortoiseGit: em cima, o código atual (esquerda) e o que vem (direita), só leitura;
// embaixo, o resultado editável. Cada conflito pendente é uma linha de aviso no resultado (a mesma regra do Core:
// JuncaoConflito.Pendentes). Ao escolher um lado, o trecho escolhido passa a ser acompanhado por uma decoração, e a
// escolha pode ser trocada quantas vezes for preciso. Os botões agem no conflito atual (setas, F7, clique ou cursor).

import { criarRealceDeConflito, filtrarLinhasDoConflito } from './realce-conflito.js';
import { criarAlvoDaNavegacao } from './alvo-da-navegacao.js';
import { ligarRolagemDoConflito } from './rolagem-conflito.js';
import { commitNaLinha, dicaDaLinha, dicaDoTrecho } from './origens-conflito.js';
import { criarComparacaoComBase } from './comparacao-base.js';
import { ligarDivisoriasDaBase } from './divisorias-base.js';
import { classificarComparacao, criarEtiquetas, tipoNaLinha } from './etiquetas-conflito.js';
import { linhaCorrespondenteNaBase } from './alinhamento-conflito.js';
import { texto } from './localizacao.js';

// Mesma expressão do JuncaoConflito.Marca (C#): a marca vem no idioma da interface, e a de outro idioma continua valendo.
const MARCA = /^\s*⚠ {2}(?:Conflito|Conflict) (\d+) (?:de|of) \d+/;

function ligarDivisoria() {
    const divisoria = document.getElementById('divisoria-conflito');
    let parteSuperior = 48;
    let arrasto = null;
    function definir(porcentagem) {
        parteSuperior = Math.max(15, Math.min(85, porcentagem));
        document.body.style.setProperty('--altura-resultado', `${100 - parteSuperior}%`);
        divisoria.setAttribute('aria-valuenow', Math.round(parteSuperior));
    }
    divisoria.addEventListener('pointerdown', (evento) => {
        if (evento.button !== 0 || !evento.isPrimary) return;
        arrasto = { ponteiro: evento.pointerId, recuo: evento.clientY - divisoria.getBoundingClientRect().top };
        divisoria.setPointerCapture(evento.pointerId);
        divisoria.focus({ preventScroll: true });
    });
    document.addEventListener('pointermove', (evento) => {
        if (arrasto?.ponteiro !== evento.pointerId) return;
        if (evento.buttons === 0) arrasto = null;
        else definir((evento.clientY - arrasto.recuo) * 100 / window.innerHeight);
    }, true);
    function encerrar(evento) {
        if (arrasto?.ponteiro === evento.pointerId) arrasto = null;
    }
    document.addEventListener('pointerup', encerrar, true);
    document.addEventListener('pointercancel', encerrar, true);
    divisoria.addEventListener('keydown', (evento) => {
        const passo = 24 * 100 / window.innerHeight;
        if (evento.key === 'ArrowUp') definir(parteSuperior - passo);
        else if (evento.key === 'ArrowDown') definir(parteSuperior + passo);
        else if (evento.key === 'Home') definir(15);
        else if (evento.key === 'End') definir(85);
        else return;
        evento.preventDefault();
    });
}

export function ligarConflito(monaco, diff, enviar, opcoesDoEditor, lembrarFoco) {
    ligarDivisoria();
    let dados = null;
    let resultado = null;
    let rolagem;
    let modelo = null;
    let avisos = null;
    let alvoResultado;
    const alvosSuperiores = new WeakMap();
    let atual = 0;
    let mudancaAtual = -1;
    let soConflitos = false;
    let mostrarPaineis = true;
    let origens = null;
    let mapaDaBase = null;
    let uriBase;
    let classificacao = null;
    let etiquetasDuplas;
    let recolher = true;
    let pendentesExibidos = null;
    const realce = criarRealceDeConflito(monaco, diff);
    const escolhidos = new Map(); // número → { decoracao, escolha }
    const ultimaLinha = new Map(); // número → linha do aviso da última vez que estava pendente
    const mudou = new monaco.Emitter();
    const comparacao = criarComparacaoComBase(monaco, opcoesDoEditor, lembrarFoco,
        (linha, lado) => selecionarNaLinha(conflitoEmCima(linha, lado)));
    ligarDivisoriasDaBase(larguras => enviar({ tipo: 'largurasDaBase', larguras }));
    const semEtiquetas = [];

    function atualizarEtiquetas() {
        const faixas = classificacao?.recebido ?? semEtiquetas;
        if (faixas.length && !etiquetasDuplas && !comparacao.ativa())
            etiquetasDuplas = criarEtiquetas(monaco, diff.getModifiedEditor());
        etiquetasDuplas?.(comparacao.ativa() ? semEtiquetas : faixas);
        comparacao.etiquetas(classificacao);
    }

    function dicaDeOrigem(m, linha) {
        if (!mostrarPaineis || (!origens && !classificacao)) return null;
        const modelos = diff.getModel();
        if (m === modelos?.original) return dicaDaLinha(origens?.atual ?? [], linha);
        if (m === modelos?.modified) {
            const tipo = tipoNaLinha(classificacao?.recebido, linha);
            const origem = tipo === 'recebido' ? origens?.recebido
                : tipo === 'base' ? commitNaLinha(origens?.base ?? [], linhaCorrespondenteNaBase(mapaDaBase.entrando, linha)) : null;
            return dicaDaLinha(origens?.entrando ?? [], linha, tipo, origem);
        }
        if (m === comparacao.modeloBase()) {
            const tipo = tipoNaLinha(classificacao?.base, linha);
            return tipo ? dicaDaLinha(origens?.base ?? [], linha, tipo) : null;
        }
        return null;
    }

    function criarResultado() {
        if (resultado) return;
        const area = document.getElementById('resultado');
        resultado = monaco.editor.create(area, { ...opcoesDoEditor, readOnly: false, codeLens: true });
        rolagem = ligarRolagemDoConflito(monaco, diff.getModifiedEditor(), resultado);
        lembrarFoco(resultado);
        observarTamanho(area, resultado);
        avisos = resultado.createDecorationsCollection();
        alvoResultado = criarAlvoDaNavegacao(resultado);
        const comando = resultado.addCommand(0, (_, numero, escolha) => escolher(numero, escolha));
        const selecionar = resultado.addCommand(0, (_, numero) => definirAtual(numero, true));
        resultado.onDidChangeModelContent(atualizar);
        resultado.onDidChangeCursorPosition((e) => selecionarNaLinha(conflitoNaLinha(e.position.lineNumber)));
        resultado.onMouseDown((e) => selecionarNaLinha(conflitoNaLinha(e.target.position?.lineNumber ?? 0)));
        // Clicar num conflito nos painéis de cima também o torna o atual.
        diff.getOriginalEditor().onMouseDown((e) => selecionarNaLinha(conflitoEmCima(e.target.position?.lineNumber ?? 0, 'atual')));
        diff.getModifiedEditor().onMouseDown((e) => selecionarNaLinha(conflitoEmCima(e.target.position?.lineNumber ?? 0, 'entrando')));
        monaco.languages.registerCodeLensProvider('*', {
            onDidChange: mudou.event,
            provideCodeLenses(m) {
                if (!dados || m !== modelo) return { lenses: [], dispose() {} };
                const lenses = [];
                for (const { numero, linha } of todos()) {
                    const range = { startLineNumber: linha, startColumn: 1, endLineNumber: linha, endColumn: 1 };
                    const escolha = escolhidos.get(numero)?.escolha;
                    const estado = !escolha ? texto('MonacoPendente', 'pendente')
                        : escolha === 'editado' ? texto('MonacoEditadoAMao', 'editado à mão')
                        : texto('MonacoUsando', 'usando {0}', dados.opcoes.find(([, e]) => e === escolha)?.[2] ?? '');
                    lenses.push({ range, command: { id: selecionar, title: texto('MonacoConflito', 'Conflito {0} · {1}', numero, estado), arguments: [numero] } });
                    for (const [titulo, opcao] of dados.opcoes) {
                        if (opcao === escolha) continue;
                        lenses.push({ range, command: { id: comando, title: titulo, arguments: [numero, opcao] } });
                    }
                }
                return { lenses, dispose() {} };
            },
        });
        monaco.languages.registerHoverProvider('*', {
            provideHover(m, posicao) {
                if (!dados) return null;
                if (m !== modelo) return dicaDeOrigem(m, posicao.lineNumber);
                const numero = conflitoNaLinha(posicao.lineNumber);
                const conflito = numero && dados.conflitos.find((c) => c.numero === numero);
                if (!conflito) return null;
                const bloco = (titulo, linhas) => ({ value: `**${titulo}**\n\n\`\`\`${m.getLanguageId()}\n${linhas.join('\n') || texto('MonacoVazio', '(vazio)')}\n\`\`\`` });
                const contents = [];
                const modelos = diff.getModel();
                for (const [lado, fonte] of [['atual', modelos.original], ['entrando', modelos.modified]]) {
                    contents.push(bloco(dados.rotulos[lado], conflito[lado]));
                    const dica = origens && dicaDoTrecho(origens[lado], fonte, conflito[lado + 'Ini'], conflito[lado + 'Len'], conflito[lado]);
                    if (dica) contents.push(dica);
                }
                return { contents };
            },
        });
    }

    function pendentes() {
        const lista = new Map();
        if (!modelo) return lista;
        for (let l = 1; l <= modelo.getLineCount(); l++) {
            const m = MARCA.exec(modelo.getLineContent(l));
            if (m) lista.set(Number(m[1]), l);
        }
        return lista;
    }

    /// Onde está cada conflito no resultado agora: a linha do aviso (pendente) ou o início do trecho escolhido.
    function todos() {
        const lista = [];
        const avisosAgora = pendentes();
        for (const c of dados?.conflitos ?? []) {
            const linha = avisosAgora.get(c.numero) ?? faixaEscolhida(c.numero)?.startLineNumber;
            if (linha) lista.push({ numero: c.numero, linha, pendente: avisosAgora.has(c.numero) });
        }
        return lista.sort((a, b) => a.linha - b.linha);
    }

    function faixaEscolhida(numero) {
        const escolhido = escolhidos.get(numero);
        return escolhido ? modelo.getDecorationRange(escolhido.decoracao) : null;
    }

    function conflitoNaLinha(linha) {
        const m = MARCA.exec(modelo?.getLineContent(linha) ?? '');
        if (m) return Number(m[1]);
        for (const [numero] of escolhidos) {
            const r = faixaEscolhida(numero);
            if (r && linha >= r.startLineNumber && linha <= Math.max(r.startLineNumber, r.endLineNumber)) return numero;
        }
        return 0;
    }

    function selecionarNaLinha(numero) {
        if (dados && numero && numero !== atual && (!soConflitos || pendentes().has(numero))) definirAtual(numero, false);
    }

    /// Conflito que ocupa a linha num dos painéis de cima (lado 'entrando' ou 'atual'), pelas posições calculadas no Core.
    function conflitoEmCima(linha, lado) {
        if (!dados || !linha) return 0;
        const c = dados.conflitos.find((x) => {
            const ini = lado === 'entrando' ? x.entrandoIni : x.atualIni;
            const len = lado === 'entrando' ? x.entrandoLen : x.atualLen;
            return ini >= 0 && linha >= ini + 1 && linha <= ini + Math.max(1, len);
        });
        return c?.numero ?? 0;
    }

    function escolher(numero, escolha) {
        const conflito = dados?.conflitos.find((c) => c.numero === numero);
        if (!conflito) return;
        const linhas = { entrando: conflito.entrando, atual: conflito.atual,
            atualDepois: [...conflito.atual, ...conflito.entrando], entrandoDepois: [...conflito.entrando, ...conflito.atual] }[escolha];
        const aviso = pendentes().get(numero);
        const faixa = aviso ? new monaco.Range(aviso, 1, aviso, modelo.getLineMaxColumn(aviso)) : faixaEscolhida(numero);
        if (!faixa) return;
        const inicio = faixa.startLineNumber;
        const vazioAntes = faixa.isEmpty() && !aviso;
        let range = faixa;
        let texto = linhas.join('\n');
        if (vazioAntes && linhas.length > 0) texto += '\n';
        else if (!vazioAntes && linhas.length === 0) {
            // Nenhuma linha: tira a linha inteira (com a quebra) e deixa um ponto vazio para poder trocar depois.
            range = faixa.endLineNumber < modelo.getLineCount()
                ? new monaco.Range(inicio, 1, faixa.endLineNumber + 1, 1)
                : new monaco.Range(Math.max(1, inicio - 1), modelo.getLineMaxColumn(Math.max(1, inicio - 1)), faixa.endLineNumber, modelo.getLineMaxColumn(faixa.endLineNumber));
        }
        resultado.pushUndoStop();
        resultado.executeEdits('conflito', [{ range, text: texto, forceMoveMarkers: true }]);
        resultado.pushUndoStop();
        const fim = inicio + Math.max(0, linhas.length - 1);
        const nova = linhas.length === 0
            ? new monaco.Range(inicio, 1, inicio, 1)
            : new monaco.Range(inicio, 1, fim, modelo.getLineMaxColumn(fim));
        const anterior = escolhidos.get(numero)?.decoracao;
        const [decoracao] = modelo.deltaDecorations(anterior ? [anterior] : [], [{
            range: nova,
            options: { stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges, isWholeLine: linhas.length > 0, className: 'gs-conflito-escolhido' },
        }]);
        escolhidos.set(numero, { decoracao, escolha });
        atualizar();
        if (soConflitos && pendentes().size > 0) navegar(1);
        else definirAtual(numero, false);
    }

    function definirAtual(numero, revelarResultado) {
        atual = numero;
        const lugar = todos().find((c) => c.numero === numero);
        alvoResultado(lugar?.linha, true);
        rolagem.suspender(() => {
            if (revelarResultado && lugar) {
                resultado.setPosition({ lineNumber: lugar.linha, column: 1 });
                resultado.revealLineInCenter(lugar.linha, monaco.editor.ScrollType.Immediate);
            }
            revelarEmCima(numero);
        });
        enviar({ tipo: 'conflitoAtual', numero, total: dados?.conflitos.length ?? 0, escolha: escolhidos.get(numero)?.escolha ?? null });
    }

    function ladosSuperiores() {
        if (!comparacao.ativa()) return [diff.getOriginalEditor(), diff.getModifiedEditor()];
        const [esquerda, , direita] = comparacao.editores();
        return [esquerda, direita];
    }

    function marcarEmCima(editor, linha, conflito) {
        if (!alvosSuperiores.has(editor)) alvosSuperiores.set(editor, criarAlvoDaNavegacao(editor));
        alvosSuperiores.get(editor)(linha, conflito);
    }

    /// Rola os painéis superiores para o conflito selecionado.
    function revelarEmCima(numero) {
        const c = dados?.conflitos.find((x) => x.numero === numero);
        if (!c) return;
        const [esquerda, direita] = ladosSuperiores();
        const lados = [[esquerda, c.atualIni, c.atualLen], [direita, c.entrandoIni, c.entrandoLen]];
        for (const [editor, ini, len] of lados) {
            marcarEmCima(editor, ini >= 0 ? ini + 1 : null, true);
            if (ini >= 0) editor.revealLinesInCenter(ini + 1, ini + Math.max(1, len), monaco.editor.ScrollType.Immediate);
        }
    }

    function atualizarExibicao(avisosAgora, mudouDiff = false) {
        if (!dados) return;
        const filtrar = soConflitos && avisosAgora.size > 0;
        const chave = [...avisosAgora.keys()].join(',');
        if (mudouDiff || pendentesExibidos !== chave) {
            pendentesExibidos = chave;
            const conflitos = dados.conflitos.filter(c => avisosAgora.has(c.numero));
            const faixas = (lado) => conflitos.filter(c => c[lado + 'Ini'] >= 0).map(c => {
                const inicio = c[lado + 'Ini'] + 1;
                return { numero: c.numero, inicio, fim: inicio + c[lado + 'Len'] };
            });
            const atual = faixas('atual');
            const entrando = faixas('entrando');
            realce.atualizar([atual, entrando], dados.conflitos.length);
            filtrarLinhasDoConflito(monaco, diff.getOriginalEditor(), atual, filtrar);
            filtrarLinhasDoConflito(monaco, diff.getModifiedEditor(), entrando, filtrar);
            comparacao.filtrar(mapaDaBase, recolher, filtrar, conflitos);
        }
        filtrarLinhasDoConflito(monaco, resultado, [...avisosAgora.values()].map(l => ({ inicio: l, fim: l + 1 })), filtrar);
    }

    function atualizar() {
        if (!dados) return;
        const avisosAgora = pendentes();
        // Desfazer pode trazer o aviso de volta: aí o conflito volta a ser pendente e esquece a escolha.
        for (const numero of avisosAgora.keys()) {
            const escolhido = escolhidos.get(numero);
            if (!escolhido) continue;
            modelo.deltaDecorations([escolhido.decoracao], []);
            escolhidos.delete(numero);
        }
        for (const [numero, linha] of avisosAgora) ultimaLinha.set(numero, linha);
        // Refazer depois de voltar a pendente tira o aviso sem passar pelo escolher: reencontra o trecho onde o aviso estava.
        for (const c of dados.conflitos) {
            if (!avisosAgora.has(c.numero) && !escolhidos.has(c.numero)) reencontrar(c);
        }
        // Depois de desfazer, refazer ou editar à mão, a escolha é a que o texto do trecho mostra agora.
        for (const [numero, escolhido] of escolhidos) escolhido.escolha = escolhaPeloTexto(numero);
        avisos.set([...avisosAgora.values()].map((linha) => ({
            range: new monaco.Range(linha, 1, linha, 1),
            options: { isWholeLine: true, className: 'gs-conflito-lado', linesDecorationsClassName: 'gs-conflito-margem',
                overviewRuler: { color: '#e45565', position: monaco.editor.OverviewRulerLane.Full } },
        })));
        rolagem.suspender(() => atualizarExibicao(avisosAgora));
        alvoResultado(avisosAgora.get(atual) ?? faixaEscolhida(atual)?.startLineNumber, true);
        mudou.fire();
        enviar({ tipo: 'pendentes', total: avisosAgora.size, sujo: modelo.getAlternativeVersionId() !== dados.versao });
        if (atual) enviar({ tipo: 'conflitoAtual', numero: atual, total: dados.conflitos.length, escolha: escolhidos.get(atual)?.escolha ?? null });
    }

    /// Procura, a partir da linha onde o aviso estava, um trecho igual a uma das opções; achou, volta a acompanhá-lo.
    function reencontrar(c) {
        const linha = ultimaLinha.get(c.numero);
        if (!linha || linha > modelo.getLineCount()) return;
        const opcoes = { atualDepois: [...c.atual, ...c.entrando], entrandoDepois: [...c.entrando, ...c.atual], entrando: c.entrando, atual: c.atual };
        for (const [escolha, linhas] of Object.entries(opcoes)) {
            if (linhas.length === 0 || linha + linhas.length - 1 > modelo.getLineCount()) continue;
            if (!linhas.every((texto, i) => modelo.getLineContent(linha + i) === texto)) continue;
            const fim = linha + linhas.length - 1;
            const [decoracao] = modelo.deltaDecorations([], [{
                range: new monaco.Range(linha, 1, fim, modelo.getLineMaxColumn(fim)),
                options: { stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges, isWholeLine: true, className: 'gs-conflito-escolhido' },
            }]);
            escolhidos.set(c.numero, { decoracao, escolha });
            return;
        }
    }

    function escolhaPeloTexto(numero) {
        const c = dados.conflitos.find((x) => x.numero === numero);
        const r = faixaEscolhida(numero);
        if (!c || !r) return 'editado';
        const texto = r.isEmpty() ? '' : modelo.getValueInRange(new monaco.Range(r.startLineNumber, 1, r.endLineNumber, modelo.getLineMaxColumn(r.endLineNumber)));
        const opcoes = { entrando: c.entrando, atual: c.atual, atualDepois: [...c.atual, ...c.entrando], entrandoDepois: [...c.entrando, ...c.atual] };
        return Object.keys(opcoes).find((k) => opcoes[k].join('\n') === texto) ?? 'editado';
    }

    function navegar(passo) {
        const conflitos = todos();
        const pendentes = soConflitos ? conflitos.filter(c => c.pendente) : [];
        const lista = pendentes.length > 0 ? pendentes : conflitos;
        if (lista.length === 0) return;
        const indice = lista.findIndex((c) => c.numero === atual);
        const proximo = indice < 0 ? (passo > 0 ? 0 : lista.length - 1) : (indice + passo + lista.length) % lista.length;
        definirAtual(lista[proximo].numero, true);
    }

    function navegarMudanca(passo) {
        if (!dados || !mostrarPaineis || soConflitos) return;
        const mudancas = diff.getLineChanges() ?? [];
        if (!mudancas.length) return;
        mudancaAtual = mudancas[mudancaAtual]
            ? (mudancaAtual + passo + mudancas.length) % mudancas.length
            : passo > 0 ? 0 : mudancas.length - 1;
        const m = mudancas[mudancaAtual];
        const [esquerda, direita] = ladosSuperiores();
        const anterior = m.originalEndLineNumber ? m.originalStartLineNumber : null;
        const posterior = m.modifiedEndLineNumber ? m.modifiedStartLineNumber : null;
        marcarEmCima(esquerda, anterior, false);
        marcarEmCima(direita, posterior, false);
        const [editor, linha] = posterior == null ? [esquerda, anterior] : [direita, posterior];
        editor.revealLineInCenter(linha, monaco.editor.ScrollType.Immediate);
    }

    return {
        mostrar(novos, uri) {
            criarResultado();
            document.body.classList.add('conflito');
            document.body.classList.toggle('conflito-so-resultado', !mostrarPaineis);
            rolagem.habilitar(mostrarPaineis);
            const anterior = modelo;
            dados = novos;
            uriBase = uri.with({ path: uri.path.replace('/resultado/', '/base/') });
            escolhidos.clear();
            ultimaLinha.clear();
            atual = 0;
            mudancaAtual = -1;
            pendentesExibidos = null;
            modelo = monaco.editor.createModel(novos.resultado, undefined, uri);
            modelo.setEOL(monaco.editor.EndOfLineSequence.LF);
            resultado.setModel(modelo);
            anterior?.dispose();
            dados.versao = modelo.getAlternativeVersionId();
            resultado.layout();
            atualizar();
            rolagem.definir(novos.ancoras);
            navegar(1);
        },
        limpar() {
            if (!dados) return;
            dados = null;
            origens = null;
            classificacao = null;
            mapaDaBase = null;
            rolagem.limpar();
            rolagem.usarEditor();
            comparacao.limpar();
            etiquetasDuplas?.(semEtiquetas);
            escolhidos.clear();
            document.body.classList.remove('conflito', 'conflito-so-resultado', 'conflito-com-base');
            realce.limpar();
            for (const editor of [diff.getOriginalEditor(), diff.getModifiedEditor(), resultado])
                filtrarLinhasDoConflito(monaco, editor, [], false);
            avisos?.clear();
            resultado?.setModel(null);
            modelo?.dispose();
            modelo = null;
            mudou.fire();
        },
        ativo: () => dados !== null,
        soResultado: () => dados !== null && !mostrarPaineis,
        exibirPaineis(valor) {
            if (mostrarPaineis === valor) return;
            mostrarPaineis = valor;
            if (!dados) return;
            rolagem.habilitar(valor);
            rolagem.suspender(() => manterPosicaoVisual(resultado, () => {
                document.body.classList.toggle('conflito-so-resultado', !valor);
                resultado.layout();
            }));
            if (valor) requestAnimationFrame(() => rolagem.sincronizar());
        },
        origens(novas) {
            if (dados?.carga === novas.carga) origens = novas.atual ? novas : null;
        },
        receberBase({ carga, comparacao }) {
            if (dados?.carga === carga) mapaDaBase = comparacao;
        },
        exibirBase({ carga, mostrar, classificar }) {
            if (dados?.carga !== carga) return;
            classificacao = mapaDaBase && classificar ? classificarComparacao(mapaDaBase) : null;
            if (comparacao.ativa() !== mostrar && (!mostrar || mapaDaBase)) {
                rolagem.suspender(() => {
                    document.body.classList.toggle('conflito-com-base', mostrar);
                    if (mostrar) comparacao.mostrar(mapaDaBase, diff.getModel(), uriBase);
                    rolagem.usarEditor(mostrar ? comparacao.editores()[2] : undefined);
                    if (!mostrar) comparacao.limpar();
                    atualizarExibicao(pendentes(), true);
                });
                requestAnimationFrame(() => { if (dados?.carga === carga && atual) revelarEmCima(atual); });
            }
            atualizarEtiquetas();
        },
        editoresDeComparacao: () => comparacao.ativa() ? comparacao.editores() : null,
        recolherIguais(valor) {
            if (recolher === valor) return;
            recolher = valor;
            if (comparacao.ativa()) rolagem.suspender(() => atualizarExibicao(pendentes(), true));
        },
        editorDoResultado: () => dados ? resultado : null,
        diferencasAtualizadas() {
            mudancaAtual = -1;
            rolagem?.suspender(() => atualizarExibicao(pendentes(), true));
        },
        filtrar(valor) {
            if (soConflitos === valor) return;
            soConflitos = valor;
            rolagem?.suspender(() => atualizarExibicao(pendentes(), true));
            if (soConflitos && !pendentes().has(atual)) navegar(1);
            else if (soConflitos) rolagem.suspender(() => revelarEmCima(atual));
        },
        opcoes(o) {
            manterPosicaoVisual(resultado, () => resultado?.updateOptions(o));
            comparacao.fonte(o);
        },
        editar(acao) {
            resultado?.focus();
            resultado?.trigger('gitstation', acao, null);
        },
        navegar,
        navegarMudanca,
        texto: () => modelo?.getValue() ?? '',
        escolherNoAtual(escolha) {
            if (atual) escolher(atual, escolha);
        },
        salvo() {
            if (dados) dados.versao = modelo.getAlternativeVersionId();
            atualizar();
        },
    };
}
import { manterPosicaoVisual, observarTamanho } from './posicao-visual.js';
