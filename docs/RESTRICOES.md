# Restrições e armadilhas conhecidas

Cada linha aqui custou tempo para descobrir. Acrescente as novas antes de terminar a tarefa.

## Git

- Todo comando Git roda sem terminal: `GIT_TERMINAL_PROMPT=0`, `GIT_EDITOR=true`, `GIT_SEQUENCE_EDITOR=true`. Nada pode depender de editor ou pergunta interativa. Rebase interativo passa o plano por `GitArgs.ComEditorDeSequencia` (um `sh -c 'cat ...'` que copia o arquivo de plano).
- O limite padrão de um comando é **5 minutos**. Comando de rede (clone, fetch, pull, push) precisa de `ComTimeout(ConsultasGit.TempoLongo)` (30 min), senão é morto no meio.
- Clone morto no meio deixa a pasta pela metade, e os objetos do Git são somente leitura no Windows. `ClonagemDeRepositorio` esvazia a pasta (só quando ela estava vazia antes).
- Valor digitado pelo usuário (hash, branch, URL, caminho) vai depois de `--end-of-options` ou de `Caminhos(...)`. Nome de branch novo: valide com `ConsultasGit.NomeDeBranchValidoAsync`.
- `git status --porcelain` inclui arquivos não rastreados: usar isso como "pasta limpa" bloqueia também por arquivo novo (é o comportamento atual do bisect e do alinhamento de checkout).
- Revert de commit de merge precisa de `-m`, que ainda não é oferecido. Em conflito, o revert é abortado automaticamente.

## Histórico

- A janela de histórico e a de cherry-pick são a mesma (`JanelaCherryPickViewModel`). O cherry-pick abre com escopo vazio (todas as branches) e sem merges; a consulta (`ConsultarProjetos`) troca para `HEAD` com merges. Mudar o padrão de um muda o do outro.
- A coluna Grafo é calculada na ordem do `git log`. Por isso a grade de commits tem `CanUserSortColumns="False"`: ordenar por outra coluna desenharia o grafo errado.
- O histórico lê o `git log` inteiro, sem paginação, e o grafo é recalculado na thread da interface a cada filtro. Em repositório muito grande isso pesa.

## Empacotamento e atualização

- O Velopack instala em `%LOCALAPPDATA%\GitStationApp` (id `GitStationApp`). A raiz tem um `GitStation.exe` de partida que lê o executável principal em `current\sq.version`. Até a v0.1.9 o executável principal se chamava `Menage.exe`; a partir da troca de nome é `GitStation.exe`. Antes da primeira release com o nome novo, teste a atualização a partir de uma instalação 0.1.9.
- Os dados ficam em `%LOCALAPPDATA%\GitStation`, separados da instalação. Pode existir um `%LOCALAPPDATA%\Menage` na máquina, do Menage original: o GitStation não deve ler nem escrever nele.
- Regras de checkout: `RegraDeCheckout.Alinhamentos` é a lista; `Origens`/`GrupoDestino` direto na regra são o formato antigo (uma regra só) e ainda valem como a primeira da lista (`RegraDeCheckout.Todos`). Use sempre `Todos`, `DaOrigem` e `UsaGrupo`; para gravar, `RegraDeCheckout.Com`.
- Os perfis de uso foram removidos. Backup de configurações antigo com a seção `perfis` ainda é aceito e essa seção é ignorada; o `perfis.json` que sobrar na pasta de dados não é lido.
- `ApplyUpdatesAndRestart` do Velopack mostra a janela nativa de progresso (estilo Windows). O app aplica com `WaitExitThenApplyUpdates(silent: true)` e mostra o aviso dele antes de sair; o instalador usa `--splashImage` (`Recursos/instalador.png`).
- `publicar.ps1` deve rodar sempre com a mesma pasta de saída entre versões: é dela que o `vpk` tira o pacote anterior para gerar o delta.

## Testes

- Testes do App que criam controles WPF rodam em `WpfDeTeste.Executar`, num único dispatcher STA compartilhado. Criar outra thread STA por teste quebrava recursos compartilhados da aplicação. `WpfDeTeste.CarregarRecursosDoApp` cria o `Application` sempre nessa thread: criado em outra, ele aparece em `Application.Current` antes dos dicionários e outro teste falha às vezes com "Texto.Legenda não encontrado".
- Testes de Git usam `GitDeTeste.Criar()`, isolado do `~/.gitconfig`: a configuração global da máquina muda o comportamento do git (autocrlf, editor, SSH).

## Ambiente

- A pasta do repositório pode ter sido criada por outro usuário do Windows (o sandbox do Codex). O git recusa com "dubious ownership". Para só consultar, use `git -c safe.directory=* ...`. Para trabalhar direto, o dono da pasta deve ser liberado com `git config --global --add safe.directory <pasta>`.
- O SDK .NET pode estar só na pasta local `..\.dotnet-gitstation` e não no PATH. Nesse caso, defina `DOTNET_ROOT` para essa pasta e chame o `dotnet.exe` de lá.
- Sem `.gitattributes` e com `core.autocrlf=true`, a maior parte do índice está em LF. Ferramenta que regrava o arquivo inteiro em CRLF faz o diff mostrar todas as linhas: confira com `git diff --stat`.

## Interface

- DataGrid com uma coluna `*` e pouco espaço espreme as colunas de largura fixa até ~20 px em vez de rolar. Ponha `MinWidth` em todas as colunas (ver a grade de commits do histórico).
- Monitor de notebook (1366×768, área útil ~728 px) é menor que vários tamanhos fixos do XAML. Toda janela passa por `CabeNaTela` (`JanelaBase` já liga; `FluentWindow` avulsa precisa chamar `CabeNaTela.Ligar`).
- Chave (`ui:ToggleSwitch`, `CheckBox`) que muda a tela: ligue em `Checked`/`Unchecked`, não em `Click`. O `Click` só vem do mouse e do teclado; pela automação (leitor de tela, UI Automation) ou por código a chave troca de estado e a tela fica com a vista antiga.
- Aplicação parcial no diff: o Git emite primeiro as remoções e depois as adições de um bloco. Para preservar a posição de linhas selecionadas no meio de uma substituição, use o alinhamento da prévia e os bytes do patch do Git.
- O Monaco compilado (`src/GitStation.App/Monaco/dist`) é versionado: o build funciona sem Node e offline. Com Node no PATH, o build recompila quando algum fonte de `Monaco/` é mais novo que o `dist`; mudou `diff.js`, `conflito.js` ou outro fonte, versione o `dist` no mesmo commit. O diff e o conflito precisam do WebView2 Runtime; sem ele, aparece um aviso para instalar ou usar TortoiseGit/WinMerge.
- A galeria não simula Ctrl: `Keyboard.Modifiers` lê o teclado físico. Para atalhos, resolva o gesto no `ServicoDeAtalhos.Mapa` e execute o comando do catálogo. O comando `paleta.abrir` age na janela **ativa**, e a galeria abre sem ativar.
- Para abrir um diff, chame `JanelaDiff.Fabrica.AbrirAsync(AlvoDoDiff, dona)`, não `Criar*` direto: só o `AbrirAsync` respeita a ferramenta de Configurações > Git. O mesmo vale para conflito: `JanelaConflito.Fabrica.AbrirAsync(repo, dona)` (TortoiseGit abre o "Resolve" dele; WinMerge, o `git mergetool` em três vias). O externo não tem "antes" para arquivo novo fora do git nem para commit raiz, e aí abre o interno.
- Monaco: um só `CoreWebView2Environment` para o app (`AmbienteMonaco`). Dois ambientes com opções diferentes na mesma pasta de dados falham com 0x8007139F; um GitStation antigo aberto com outra versão também trava a pasta.
- Monaco: o WebView fica com o teclado. Atalhos da janela (F5, Ctrl+PgUp/PgDn, Ctrl+S) voltam pelo `diff.js` como mensagem `tecla`. O WebView2 só inicia com o controle visível: mostre o painel antes do `IniciarAsync`.
- Monaco: o modelo tem um fim de linha só. Arquivo com CRLF e LF misturados abre só leitura no diff, para a gravação não trocar os fins. No conflito o texto vai em LF e o `FormatoArquivo` devolve o fim de linha original.
- Monaco: CodeLens no diff exige `diffCodeLens: true`; sem isso os botões acima do conflito não aparecem.
- Monaco e memória (medido em 2026-11-28): o primeiro diff aberto custa ~490 MB de working set (navegador, GPU e renderizador), e cada janela a mais, ~160 MB. Minimizada, a janela pede `MemoryUsageTargetLevel.Low` e o working set cai pela metade; fechada, tudo volta.
- Capturas do WPF (`RenderTargetBitmap`, galerias, `PrintWindow`) saem 100% transparentes com o Windows bloqueado ou a sessão remota desconectada: o WPF não desenha nada e `RenderCapability.Tier` vira 0. Antes de caçar bug de layout num PNG vazio, confira se a sessão está conectada e desbloqueada.
- Cores do tema: as paletas de base (`PaletasBase`) podem parar em `ConsoleBotaoHover`, e `DerivacaoDePaleta.Completar` preenche o resto (papéis da lateral e do logo). Papel novo em `PapelDeCor` precisa de valor ali e nas paletas completas (`Clara`, `Escura`), senão os temas derivados ficam sem a cor.
- Lateral azul-marinho: `Tema/CoresDaLateral.xaml` redefine os recursos `Tema.*` (e alguns do WPF UI, como o interruptor) dentro do painel da lateral. Controle novo dentro dela tem de usar `DynamicResource Tema.*`; cor fixa ou `StaticResource` ignora a redefinição e fica com a cor do centro, escura sobre escuro.
- Barra de título integrada (`JanelaBase.TituloIntegrado`): o `ui:TitleBar` do WPF UI responde HTCAPTION ao Windows em toda a sua área, pela geometria, não pelo hit test do WPF. Tudo o que fica na faixa dela vira área de arrastar, menos o que `ArrasteDoTitulo.EhInterativo` reconhece (botão, campo, lista, `Thumb` ou `AcessoPorTeclado.Ativar`); controle clicável de outro tipo na faixa precisa entrar ali. Não desligue `IsHitTestVisible` da barra: o WPF UI para de responder ao Windows e os botões e o arrastar somem. Para o clique passar ao conteúdo, o fundo dela é nulo (`{x:Null}`), não `Transparent`.
- Estilo de cabeçalho de grade: use `BasedOn="{StaticResource DefaultDataGridColumnHeaderStyle}"` (chave do WPF UI). `{x:Type DataGridColumnHeader}` cai no estilo nativo do WPF e o cabeçalho muda de altura e recuo.
- Tema do editor (Monaco): o tema chega pronto do C# (`TemasDoEditor` → `MontadorDoTemaMonaco`) na mensagem `tema`; o `diff.js` só chama `defineTheme`. As chaves de cor (`editor.background`, `diffEditor.*`) vão como chave de dicionário e não passam pela política camelCase da ponte; as regras de token levam a cor sem `#`, e as cores com transparência são `#RRGGBBAA`. Tema com chave errada não dá erro: o Monaco herda o `vs`/`vs-dark` e o tema fica pela metade (os testes conferem as `CoresMinimas`). "GitStation" e "Acompanhar o app" seguem o tema do app por `ServicoDoTemaDoEditor` (escuta `TemaMudou`); os outros são fixos.
- Famílias de cor: os ids são os antigos (`azul-*`, `esmeralda-*`, `ameixa-*`, `grafite-*`) para não perder o tema salvo; `grafite` hoje é a família Laranja. A família Nacional (`verde-amarelo-*`) saiu: `CatalogoDeTemas.IdsAntigos` faz o id antigo abrir o Amarelo do mesmo lado (tema.json, backup importado, par de tema privado). Família que sair do catálogo entra nesse mapa, senão o usuário cai no Escuro. Cor do logo como destaque vai ajustada (mais escura no claro, mais clara no escuro) até passar nos testes de contraste; o amarelo no claro só passa (3 sobre o painel) num ouro fechado (`#B88400`).
- Texto sobre o destaque é o papel `TextoSobreDestaque` (recurso `Tema.TextoSobreCor` e as chaves do WPF UI de texto sobre destaque): branco, e quase preto onde o branco não se lê (família Amarelo; cor de destaque clara escolhida pelo usuário, por `DerivacaoDePaleta.TextoSobre`). Ele fica fora das regras de cor única e de "claro sem branco puro". Com texto branco, o interruptor, o checkbox e o rádio ficam como o WPF UI desenha (no escuro a marca dele é preta); só o texto escuro substitui essas chaves.
- `JanelaDiff` e `JanelaConflito` são `FluentWindow` avulsas, não `JanelaBase`: a faixa do logo (`FaixaDoLogo`) e o fundo da barra de título (`Tema.Fundo`) estão no XAML delas. Janela nova fora da `JanelaBase` precisa dos dois, senão a barra fica no cinza padrão do WPF UI.
