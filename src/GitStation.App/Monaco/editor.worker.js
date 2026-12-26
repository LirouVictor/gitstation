// Entrada do worker do editor: a do Monaco, com a comparação dos trechos enormes trocada antes de ele começar.
import { ligarComparacaoLonga } from './comparacao-longa.js';
import './node_modules/monaco-editor/esm/vs/editor/editor.worker.js';

ligarComparacaoLonga();
