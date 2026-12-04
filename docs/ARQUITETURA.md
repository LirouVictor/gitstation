# Arquitetura

## Projetos

| Projeto | O que é |
|---|---|
| `src/GitStation.Core` | Motor, **sem WPF**. Uma pasta por assunto (`Repos`, `Operacoes`, `Historico`, `Diff`...). Mapa em `MAPA.md`. |
| `src/GitStation.App` | WPF (net10.0-windows) sobre o design system (`Tema/`, `Controles/`). Gera `GitStation.exe`. Só fala com o Core por interfaces e serviços. |
| `src/GitStation.TestKit` | Apoio aos testes: repositórios Git descartáveis, Git isolado, runner, diálogos, janelas e progresso falsos. |
| `tests/GitStation.Tests` | xUnit + FluentAssertions do Core. Testes de Git rodam de verdade em `%TEMP%`. |
| `tests/GitStation.App.Tests` | Testes do App: view models, temas, barra, paleta, telas montadas sem mostrar janela (`WpfDeTeste`). |

Raiz: `Directory.Build.props` (C# 12, nullable, avisos como erro, analisadores), `Directory.Packages.props` (versões centralizadas), `.editorconfig`, `publicar.ps1` (empacotamento Velopack) e `.github/workflows/release.yml`.

## Contratos

| Contrato | Função |
|---|---|
| `Resultado<T>` / `Erro` | Ok ou erro com **causa**, **explicação** e **ação sugerida**. O motor devolve; a tela só exibe. |
| `IProcessoRunner` | Único ponto que cria processos (bytes ou texto, timeout, cancelamento com kill da árvore). Nunca lança por falha do processo. |
| `GitArgs` / `Git.Em(repo)` | Builder imutável: `Git.Em(r).Comando("push").Opcao("-u").Argumento("origin")`. Cada valor é um argumento separado. `Caminhos(...)` põe `--` antes; `Config(k, v)` vira `-c k=v`; `ComTimeout(...)` troca o limite de 5 minutos. |
| `IGit` / `GitExecutor` | Roda o git com `GIT_TERMINAL_PROMPT=0`, `GIT_EDITOR=true`, `GIT_SEQUENCE_EDITOR=true`, `GIT_PAGER=cat`, `GIT_MERGE_AUTOEDIT=no`. Código diferente de 0 vira `Erro` classificado (`GitErros`, `FalhasDoGit`). Com o log detalhado ligado, escreve comando e saída no painel Saída, sem credenciais (`DetalhesDoGit`). |
| `ConsultasGit` | Leituras comuns: branch atual, ref existe, operação em andamento (rebase, merge, cherry-pick, revert), pendências. `TempoLongo` (30 min) para comandos de rede. |
| `IAmbienteSsh` | Variáveis de SSH dos processos Git. No app vale `AmbienteSshConfigurado` (Configurações → SSH: Git, OpenSSH ou Plink). |
| `Armazenamento<T>` / `PastaDeDados` | JSON tipado `{versao, dados}` em `%LOCALAPPDATA%\GitStation`. Escrita atômica, migração por versão, nunca sobrescreve arquivo mais novo ou corrompido. |
| `IProjetos` / `CatalogoDeProjetos` | Projetos, grupos e marcados (`projetos.json`). |
| `IProgresso`, `IServicoDeDialogos`, `IServicoDeJanelas` | O Core nunca abre janela. O App implementa. Janelas são pedidas por id (string). |
| `IComando`, `ICatalogoDeComandos`, `IModulo` | Pílulas, menus e paleta Ctrl+K leem **o mesmo catálogo**. Cada comando declara `PodeExecutar()`. |
| `OperacaoEmLote<TOpcoes, TResultado>` | Fluxo único: validar → prévia → confirmar → por projeto (progresso, exceção isolada, "parar após o atual") → resumo ok/aviso/erro. |
| `IExecutorDeOperacoes` | Ponto único para rodar operações. Decoradores, de fora para dentro: **log → proteção de branches → convenção de commit → execução**. |
| `CoordenadorDeOperacoes` | Uma operação por vez na interface; o App consulta `EmAndamento` para travar ações. |
| `IResolvedorDeConflitos` | Quando merge, rebase ou cherry-pick param em conflito, o Core pergunta (continuar, pular, abortar, pausar) e o App mostra a tela de decisão. |

## Como adicionar uma operação

Moldes: `Operacoes/Fetch/FetchEmLote.cs` (vários projetos) e `Operacoes/Reset/ResetEmProjeto.cs` (um projeto, com plano revalidado).

1. Crie `GitStation.Core/Operacoes/<Assunto>/MinhaOperacao.cs` herdando `OperacaoEmLote<TOpcoes, TResultado>`. Implemente `Id`, `Nome` e `ExecutarEmProjeto` (devolva `ResultadoDoProjeto.Ok/Aviso/Falha`).
2. Se altera algo: sobrescreva `MontarPreviaAsync` (a confirmação é automática). Se reescreve histórico ou publica: `Destrutiva => true` (a proteção de branches passa a valer).
3. Revalide no `ExecutarEmProjeto` o que a prévia mostrou (HEAD, branch, operação em andamento) e recuse se mudou.
4. Não escreva `try/catch`, progresso nem resumo: vêm do fluxo e dos decoradores.
5. Registre no DI (`GitStationCoreExtensions` ou `OperacoesDeLoteExtensions`) e ligue o comando no módulo do App (`ModuloOperacoesLote`, `ComandosDaJanela`).
6. Teste em repositório descartável, no estilo de `tests/GitStation.Tests/OperacoesLote/ResetTests.cs`.

## Como adicionar um módulo

1. Pastas: `GitStation.Core/<Modulo>`, `GitStation.App/Modulos/<Modulo>` (quando houver tela) e testes em `tests/GitStation.Tests/<Modulo>`.
2. Classe `<Modulo>Modulo : IModulo` com `Registrar(ICatalogoDeComandos)` adicionando seus `Comando(...)`.
3. `services.AddModulo<MeuModulo>()`. Id de comando repetido lança na partida.
4. Dados: `Armazenamento<T>`. Diálogos: `IServicoDeDialogos`. Processos: `IProcessoRunner`/`IGit`.

## Ligação no app

`ComposicaoDoApp.Montar` registra `AddGitStationCore(pasta)` (runner, git, catálogo, executor com decoradores), o SSH configurado, as telas e os módulos. `App.xaml.cs` aplica a importação de configurações pendente **antes** de montar os serviços, inicia tema e aparência e abre a janela principal.

## TestKit

- `RepositorioDescartavel.Criar()`: repositório em `%TEMP%` com `origin` local e as branches `main`, `develop` e `feature/exemplo` publicadas. `Commitar`, `CriarBranch`, `AvancarOrigin()` (simula outra pessoa) e `Rodar(...)`. `Dispose` apaga tudo.
- `GitDeTeste.Criar()`: `GitExecutor` isolado do `~/.gitconfig` e do SSH da máquina.
- `RunnerFalso`: não cria processo; guarda os comandos e responde o que o teste definir (bom para conferir argumentos e timeout).
- `DialogosFalsos`, `JanelasFalsas`, `ProgressoGravador`.
- Testes do App que criam controles WPF: `WpfDeTeste.Executar(() => ...)`, que roda tudo num único dispatcher STA.
## Idioma da interface

O seletor em **Configurações → Aparência e interface** grava o código de cultura em `aparencia.json`. O app carrega essa preferência antes de abrir a interface. Português do Brasil é o padrão e fornece os textos para chaves sem tradução. A escolha passa a valer ao reiniciar.

Use a mesma chave de `Localizacao/Textos.resx` em XAML (`{loc:Texto Chave}`) e C# (`Textos.Ler` ou `Textos.Formatar`). Para incluir outro idioma, adicione `Textos.<cultura>.resx`, mantenha os mesmos marcadores de formatação e registre a cultura em `IdiomasDaInterface.Disponiveis`. IDs de comandos, preferências e seções de navegação devem continuar estáveis, mesmo quando os rótulos mudam.

A prévia em inglês cobre a janela principal, a navegação e a aparência nas Configurações, a situação da grade, os menus de comandos, o explorador, o histórico, as principais ações Git em lote, o diff local e a tela de atualizações. Parte dos avisos e dos detalhes gerados pelo Core ainda usa português. A ponte também envia o idioma e os recursos à página do Monaco antes de ela inicializar. O Monaco usa seus próprios textos padrão em inglês e o mapa NLS existente em português. As marcações de conflito produzidas pelo Core continuam no formato que o editor usa para reconhecer um conflito pendente.
