# Tradução da interface

O GitStation fala português do Brasil (padrão) e inglês. O idioma é escolhido em **Configurações → Aparência e interface** e vale depois de reiniciar o app. O próprio painel avisa isso e oferece **Reiniciar agora**.

## Onde ficam os textos

| Arquivo | O que guarda | Como ler |
|---|---|---|
| `src/GitStation.App/Localizacao/Textos.resx` | Texto das telas: rótulos, dicas, títulos, diálogos do app, chaves `Monaco*` que a ponte manda ao editor | XAML: `{loc:Texto Chave}`. C#: `Textos.Ler("Chave")`, `Textos.Formatar("Chave", a, b)` |
| `src/GitStation.Core/Localizacao/Mensagens.resx` | Mensagens geradas pelo Core: resultado de operação, prévia, aviso, erro explicado, nota do diff, **todas as formas de plural** | `Mensagens.Ler`, `Mensagens.Formatar`, `Plural.De` |
| `*.en.resx` ao lado de cada um | A mesma chave, em inglês | — |
| `src/GitStation.App/Monaco/textos.js` | Textos internos do Monaco em português (índices do NLS do monaco-editor). Em inglês o Monaco usa os próprios textos | — |
| `CHANGELOG.md` e `CHANGELOG.en.md` (raiz) | Notas de cada versão, em português e em inglês, incluídas no Core (`GitStation.Changelog` e `GitStation.Changelog.en`) | `HistoricoDeVersoes.Incorporado` escolhe pelo idioma da interface; versão que faltar no inglês aparece em português |

Chave nova entra no `.resx` português **e** em todas as traduções, com os mesmos marcadores `{0}`, `{1}`. O teste `ArquivosDeTraducaoTests` acusa chave faltando, texto vazio e marcador diferente.

## Plural

Contagem com palavra (`1 arquivo`, `3 arquivos`) usa `Plural.De(quantidade, "Arquivos")`, que lê `Arquivos_Um` ou `Arquivos_Outros` em `Mensagens.resx`, com `{0}` no lugar do número. A regra é a do português e do inglês (singular só para 1). Plural mora sempre no Core, mesmo quando só o app o usa: `Plural` não enxerga `Textos.resx`. O `ArquivosDeTraducaoTests` confere que toda chave plural tem as duas formas e recebe a quantidade; o `PluralTests` roda nos dois idiomas.

## Identificador não é texto

O que é gravado em preferência, usado como chave de dicionário ou comparado no código fica estável e sem acento, e o texto exibido sai do recurso na hora de mostrar:

- Seções das Configurações e da transferência de configurações: ids ASCII (`"aparencia"`, `"projetos"`).
- Grupos do catálogo de comandos e `IModulo.Nome`: ids (`"Configuracoes"`, `"Aparencia"`); a paleta mostra `BuscaDeComandos.NomeDoGrupo`.
- Pílula da barra: `DefinicaoDePilula.Texto` é o id salvo na personalização da barra; `Rotulo` é o que aparece.
- `ArquivoTexto.FimMisto` (fim de linha misto) e `PaletaDeSintaxe.Automatica`/`TextoSimples`: ids; o nome vem do recurso.
- `SyncEmLote.NomeDaAcao`: id da pílula de pull com stash.
- Temas: o id (`azul-escuro`) é o salvo; o nome vem de `Textos` (`TemaAzulEscuro`).

Mudar um desses ids quebra configuração salva. Para trocar o que o usuário lê, mude o recurso.

## Datas e números

Exibição usa o formato da cultura do Windows (`"d"`, `"g"`, `CultureInfo.CurrentCulture`). O app sobrescreve o `Language` dos elementos WPF com essa cultura na abertura, porque o `StringFormat` do WPF usaria en-US. Nome de branch, de backup, de stash e mensagem de log continuam com formato fixo (`yyyyMMdd-HHmmss`): não são exibição.

## O que fica em português de propósito

- Galerias, roteiros de captura e mensagens de log: ferramentas de desenvolvimento.
- Exceção de programação (`InvalidOperationException`, `ArgumentException`): indica bug, não é mensagem para o usuário.
- Trechos da saída do git que o código compara (`FalhasDoGit`, git em português) e os marcadores de conflito (`ConflitoTexto`).

O `LiteraisEmPortuguesTests` varre os `.cs` do App e do Core e falha em literal com acento fora disso; nos `.xaml` do App, falha em atributo com acento que não use `{loc:Texto}`. A lista de exceções do teste é curta e cada item diz o motivo; exceção que deixa de ser usada também falha. O `PortuguesSemAcentoTests` cobre o resto pelo vocabulário: acusa palavra que existe nos recursos em português e em nenhum em inglês, em texto do XAML (atributo ou corpo do elemento) e em frase no C#. Palavra solta no C# (`"Pendente"`) continua passando, porque costuma ser id: revise o diff.

## Notas de versão

Cada release registra as duas versões: a seção `## X.Y.Z - AAAA-MM-DD` entra em `CHANGELOG.md` e em `CHANGELOG.en.md`, com a mesma data. O `release.yml` recusa a tag se faltar uma delas e grava nas notas da release e do pacote o português, uma linha `### English` e o inglês. O app (`HistoricoDeVersoes.DoFeed`) mostra só a parte do idioma da interface; versões até a 0.2.36 não conhecem a marca e mostram as duas, sem sujeira (o título `English` fica sem itens e é pulado). O `HistoricoDeVersoesTests` compara versões e datas dos dois arquivos.

## Incluir um idioma

1. Copie `Textos.en.resx` para `Textos.<código>.resx` e `Mensagens.en.resx` para `Mensagens.<código>.resx` e traduza os valores, mantendo chaves e marcadores.
2. Acrescente `new("<código>", "<nome no próprio idioma>")` em `IdiomasDaInterface.Disponiveis` (a única lista de idiomas; o seletor e o aviso de reiniciar leem dela).
3. Se o Monaco não tiver o idioma, acrescente um mapa como o de `textos.js` em `traducoesDoMonaco`; sem ele, o editor fica com os textos em inglês.
4. Plural com regra diferente de "1 é singular" (polonês, russo, árabe) pede mudar `Plural.De` antes.
5. Rode `ArquivosDeTraducaoTests` e abra as telas com o idioma novo: texto longo estoura botão e coluna.
