// Linguagens com realce (tokenizador Monarch, carregado só quando um arquivo dela abre).
import './node_modules/monaco-editor/esm/vs/languages/definitions/bat/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/cpp/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/csharp/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/css/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/dockerfile/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/go/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/html/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/ini/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/java/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/javascript/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/kotlin/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/less/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/markdown/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/mysql/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/pgsql/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/php/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/powershell/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/python/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/ruby/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/rust/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/scss/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/shell/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/sql/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/swift/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/typescript/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/vb/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/xml/register.js';
import './node_modules/monaco-editor/esm/vs/languages/definitions/yaml/register.js';
// JSON: só o realce (tokenizador do jsonc-parser, na própria página). Validação, sugestões e formatação pediriam o worker
// do JSON, que fica de fora como os outros serviços de linguagem.
import { jsonDefaults } from './node_modules/monaco-editor/esm/vs/languages/features/json/register.js';
import { languages } from './node_modules/monaco-editor/esm/vs/editor/editor.api.js';
import { language as java } from './node_modules/monaco-editor/esm/vs/languages/definitions/java/java.js';

jsonDefaults.setDiagnosticsOptions({ validate: false });
jsonDefaults.setModeConfiguration({
    tokens: true, documentFormattingEdits: false, documentRangeFormattingEdits: false, completionItems: false, hovers: false,
    documentSymbols: false, colors: false, foldingRanges: false, diagnostics: false, selectionRanges: false,
});

// XHTML usa a gramática XML para reconhecer a declaração XML, CDATA e atributos com namespace.
languages.register({ id: 'xml', extensions: ['.xhtml', '.pom', '.jrxml', '.tld', '.wsdl', '.xmi', '.fxml', '.jnlp', '.nuspec', '.resx', '.vcxproj', '.vbproj', '.fsproj'] });
languages.register({ id: 'json', extensions: ['.jsonc', '.json5', '.webmanifest', '.code-workspace'], filenames: ['.prettierrc', 'composer.lock'] });
languages.register({ id: 'ini', extensions: ['.cfg', '.conf'], filenames: ['.npmrc', '.env'] });
languages.register({ id: 'shell', extensions: ['.zsh', '.ksh'], filenames: ['gradlew', 'mvnw'] });
languages.register({ id: 'yaml', filenames: ['.clang-format'] });

// Java com tipos, métodos e constantes à parte: o tokenizador original chama tudo de "identifier" e o tema não teria
// como pintar String, total() e LIMITE de cores diferentes. A ordem importa: constante, tipo, chamada e só então o resto.
const identificador = java.tokenizer.root.findIndex((regra) => Array.isArray(regra) && String(regra[0]) === String(/[a-zA-Z_$][\w$]*/));
if (identificador >= 0) {
    java.tokenizer.root.splice(identificador, 0,
        [/[A-Z][A-Z0-9_]*[A-Z0-9](?![\w$])/, 'constant'],
        [/[A-Z][\w$]*/, 'type.identifier'],
        [/[a-z_$][\w$]*(?=\s*\()/, { cases: { '@keywords': 'keyword.$0', '@default': 'function' } }],
    );
}
languages.setMonarchTokensProvider('java', java);
