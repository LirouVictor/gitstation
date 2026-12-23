# Mapa do sistema

Onde fica cada funcionalidade. Caminhos relativos a `src/`. A tela fica no App e a regra no Core; quando as duas existem, aparecem na mesma linha.

## Dashboard e projetos

| Funcionalidade | App | Core |
|---|---|---|
| Janela principal, grade de projetos, barra lateral de grupos | `GitStation.App/Modulos/JanelaPrincipal/JanelaPrincipal*`, `GradeDeProjetosViewModel`, `BarraLateralViewModel` | `GitStation.Core/Estado/` (situação de cada repositório: `LeitorDeSituacao`, `StatusPorcelainV2`) |
| Processos e conflitos por projeto | `JanelaPrincipal/JanelaPrincipal.MenuDaGrade`, `IndicadorDeProcessos`, `GradeDeProjetosViewModel` | `Estado/StatusPorcelainV2`, `Operacoes/EmAndamento` |
| Painel de atividades por repositório | `JanelaPrincipal/PainelDeAtividade`, `JanelaPrincipal.Atividade` | `Operacoes/AtividadeDaSessao`, `Operacoes/Resultados` |
| Pull requests na grade | `JanelaPrincipal/GradeDeProjetosViewModel.PullRequests`, `ItemDeProjeto.PullRequest` | `Repos/LeitorDePullRequest` |
| Barra de pílulas (Fetch, Pull, Commit...) e personalização | `JanelaPrincipal/BarraDeAcoesViewModel`, `OrganizacaoDaBarra`, `JanelaPrincipal.PersonalizarBarra` | `Comandos/` (catálogo) |
| Menu de contexto do projeto | `JanelaPrincipal/JanelaPrincipal.MenuDaGrade`, `AcoesDoProjeto` | — |
| Cadastrar, clonar e inicializar repositórios | `JanelaPrincipal/PainelDeProjetos` | `Projetos/` (`CatalogoDeProjetos`, `ResolvedorDeProjetos`), `Repos/ClonagemDeRepositorio` |
| Pasta raiz, repositórios ocultos e Remover projeto | `JanelaPrincipal/PainelDeProjetos.Raiz` | `Projetos/ResolvedorDeProjetos` (`RepositoriosDaRaiz`, `Descobertos`), `CatalogoDeProjetos` (`Ocultos`, `ComOcultos`, `SemProjeto`), `MigracaoDasFamilias` |
| Grupos | `Configuracoes/PainelDeGrupos` | `Projetos/CatalogoDeProjetos` |
| Coluna Versão (arquivo e propriedade por projeto) | `JanelaPrincipal/GradeDeProjetosViewModel` | `Estado/ArquivoDeVersao` |
| Painel Saída e log detalhado do Git | `JanelaPrincipal/SaidaViewModel` | `Saida/` (`SaidaDeOperacoes`, `DetalhesDoGit`) |
| Layout opcional da tela de projetos (barra flutuante, grupos, Saída em faixa) e lateral com saúde dos grupos, cartão Esquecidos (branches para limpar, stashes) e anel do fetch | `JanelaPrincipal/JanelaPrincipal.LayoutOpcional`, `GradeDeProjetosViewModel.Layout`, `BarraLateralViewModel`, `StashDaLateral`, `Controles/BarraDeSaude`, `Controles/AnelDeProgresso` | `Operacoes/AtividadeDaSessao`, `Estado/UltimoCommit`, `Estado/StashesGuardados`, `Estado/BranchesParaLimpar`, `Operacoes/Limpeza`, `Personalizacao/PreferenciasDeAparencia` |
| Paleta Ctrl+K | `Controles/PaletaDeComandos*`, `BuscaDeComandos` | `Comandos/`, `Busca/` |

## Operações Git

Telas e formulários em `GitStation.App/Modulos/OperacoesLote/` (`AcoesDeBranch`, `AcoesDeCommitEPush`, `AcoesDeManutencao`, `AcoesDeFerramentas`, `AcoesDeReset`) e `JanelaPrincipal/AcoesGit*`. Regras em `GitStation.Core/Operacoes/<Assunto>/`:

| Assunto | Pasta no Core |
|---|---|
| Fetch, Pull, Pull com rebase, Pull com stash | `Operacoes/Fetch`, `Operacoes/Pull`, `Operacoes/Sync` |
| Commit (inclusive somente staging ou criar branch em detached HEAD), Push, Push multirremoto | `Operacoes/Commit`, `Operacoes/Push`, `Operacoes/Ferramentas/PushMultiRemotoEmLote`, `Repos/DestinoRemoto` |
| Resumo no rodapé da confirmação de commit em lote | `OperacoesLote/ResumoDoCommit`, `Formulario/JanelaDeFormulario.Arquivos` |
| Amend do último commit (caixa na tela de Commit; o Amend… do menu abre a mesma tela) | App: `OperacoesLote/AcoesDeCommitEPush`, `Formulario/JanelaDeFormulario.Amend`; Core: `Operacoes/Commit/AmendEmProjeto` |
| Gerenciar remotos, escolher o pai no revert de merge | App: `OperacoesLote/AcoesDeEdicaoGit`; Core: `Operacoes/Remotos`, `Operacoes/Revert` |
| Checkout e alinhamento de dependências por tag | `Operacoes/Checkout` (`CheckoutEmLote`, `AlinhamentoDeCheckout`) |
| Tags locais que divergem do origin (aviso no fetch, pergunta no checkout, Atualizar tags divergentes com backup) | `Operacoes/Tags` (`TagsDoOrigin`, `AtualizarTagsEmLote`; tela: `AcoesDeFerramentas.TagsDivergentesAsync`) |
| Criar, renomear, excluir branch/tag; limpeza de branches | `Operacoes/CriarBranch`, `Renomear`, `Excluir`, `Limpeza` |
| Comparar branches locais e remotas, Fetch e diff de commits exclusivos | App: `Modulos/Branches/JanelaCompararBranches`; Core: `Repos/LeitorDeBranches` |
| Tela de branches locais de um projeto (botão direito: comparar, checkout, mesclar, renomear, excluir) | App: `Modulos/Branches/JanelaDeBranches`; Core: `Repos/LeitorDeBranches` |
| Merge, rebase, cherry-pick ou revert pela metade (continuar, pular, abortar) | `Operacoes/EmAndamento` (menu: `JanelaPrincipal.MenuDaGrade`) |
| Merge de branch local (`ComDevelopEmLote`, id `git.merge-local`) | `Operacoes/ComDevelop` |
| Rebase | `Operacoes/Rebase` (`RebaseEmLote`, `ConflitoDeRebase`) |
| Rebase interativo (plano, texto do plano, commit de outra branch ou tag, execução guiada, backup, autosquash; atalhos no botão direito do histórico) | Core: `Operacoes/RebaseInterativo` (`EditorDoPlano`, `TextoDoPlano`, `PreparoDoRebase`, `ExecucaoDoRebase`); App: `Modulos/RebaseInterativo/JanelaRebaseInterativo`, coordenação em `JanelaPrincipal/AcoesGitAvancadas.Rebase` e menu em `CherryPick/JanelaCherryPick.Rebase` |
| Bisect, combinar commits | `Operacoes/GitAvancado*` (telas: `JanelaPrincipal/JanelaDeBisect` e coordenação em `AcoesGitAvancadas`) |
| Aplicar patch (colar, abrir ou arrastar `.patch`/`.diff`; prévia com checagem, 3 vias com o resolvedor, `git am` para format-patch) | Core: `Operacoes/Patch` (`TextoDoPatch`, `LeitorDePatch`, `AplicarPatch`, `AplicarPatch.Am`); App: `Modulos/Patch/JanelaAplicarPatch`, coordenação em `OperacoesLote/AcoesDeEdicaoGit` e menu em `JanelaPrincipal.MenuDaGrade` |
| Worktrees: sub-linhas na grade, janela Worktrees (lista e detalhe, limpar registro sem pasta), Nova worktree (3 modos, cópia dos ignorados), Remover com prévia (stash ou descartar, branch com backup), lote nos marcados, checkout recusado com "Ir para essa worktree", coluna "Aberta em" nas Branches e ícone no histórico | App: `Modulos/Worktrees/` (`AcoesDeWorktrees`, `JanelaDeWorktrees`, `JanelaNovaWorktree`, `JanelaRemoverWorktree`, `JanelaNovaWorktreeEmLote`, `ComandosDeWorktrees`), `JanelaPrincipal/ItemDeProjeto.Worktrees`, `GradeDeProjetosViewModel.Worktrees`; Core: `Worktrees/` (`DeteccaoDeWorktree`, `LeitorDeWorktrees`, `CriacaoDeWorktree`, `CopiaDeIgnorados`, `RemocaoDeWorktree`, `WorktreesEmLote`, `PreferenciasDeWorktrees`), `Projetos/ResolvedorDeProjetos.SepararWorktrees`, `Operacoes/GitAvancado` (`InterpretarWorktrees`) |
| Reset soft/mixed/hard, revert, desfazer último commit | `Operacoes/Reset`, `Operacoes/Revert`, `Operacoes/DesfazerCommit` |
| Stash e stash pop/apply | `Operacoes/Stash` (telas: `JanelaPrincipal/JanelaDeStash*`) |
| Status, diagnóstico, buscar commit, commits não enviados, tag em massa, Git Doctor | `Operacoes/Status`, `Diagnostico`, `BuscarCommit`, `Ferramentas` |
| Tabela de resultados de Buscar commit nos projetos | `OperacoesLote/JanelaResultadosDaBuscaDeCommit`, `AcoesDeManutencao` |
| Proteção de branches e convenção de commit | `Protecao/`, `Operacoes/Decoradores` |

## Histórico e cherry-pick

| Funcionalidade | App | Core |
|---|---|---|
| Histórico de commits (consulta) e janela de cherry-pick: a mesma tela em dois modos | `Modulos/CherryPick/JanelaCherryPick*`, `PainelDeHistorico` | `Historico/LeitorDeHistorico`, `IndiceCommits`, `MapaBranches` |
| Combinar commits no histórico | `JanelaCherryPick`, `AcoesGitAvancadas`, formulário de revisão e diff de revisões | `Operacoes/GitAvancado.Combinar.cs`, `Diff/ServicoDiff` |
| Busca de alterações por arquivo e conteúdo no histórico | `Modulos/CherryPick/JanelaBuscaDeAlteracoes` | `Historico/BuscaDeAlteracoes` |
| Coluna Grafo (faixas nas cinco cores do logo) | `CherryPick/DesenhoDoGrafo` | `Historico/GrafoDeCommits` |
| Detalhes e arquivos do commit | `PainelDeHistorico` | `CherryPick/DetalhesDoCommit` |
| Comparar estados de dois commits ou o saldo do intervalo inclusivo | `CherryPick/PainelDeHistorico`, `Diff/JanelaDiff` | `Diff/ServicoDiff`, `Diff/RoteadorDeDiff` |
| Explorar revisão (Ctrl+P para buscar arquivo e Ctrl+F para buscar no conteúdo, `PedidoExploradorGit.Arquivo` abre já num arquivo), reflog | `CherryPick/JanelaExploradorGit` (`.Busca`), `Diff/Monaco/PainelArquivoMonaco`, `Monaco/arquivo.js` | `Historico/ExploradorGit` (`ListarArquivosAsync`), `Busca/IndiceDeSugestoes` (modo caminho) |
| Blame no Monaco (coluna com um bloco por commit, cor da idade, dica com a mensagem, clique abre o diff) | `CherryPick/JanelaBlame`, `Diff/Monaco/PainelBlameMonaco`, `Monaco/blame.js` | `Historico/ExploradorGit.Arquivo` (`BlameAsync`), `Historico/ConsultasDeArquivo` (`LeitorDeBlame`, `DataRelativa`) |
| Histórico do arquivo (segue renomes, +/−, diff do arquivo no commit, abrir na revisão e blame na revisão) | `CherryPick/JanelaHistoricoDoArquivo` (com `Diff/Monaco/PainelMonaco`) | `Historico/ExploradorGit.Arquivo` (`HistoricoDoArquivoAsync`), `Historico/ConsultasDeArquivo` (`LeitorDoHistoricoDoArquivo`) |
| Histórico das linhas selecionadas no Explorador e em diffs de revisões | `CherryPick/JanelaHistoricoDoArquivo`, `Monaco/historico-de-linhas.js` | `Historico/HistoricoDeLinhas` (`HistoricoDeLinhasAsync`) |
| Cherry-pick imediato, stash de commits e fila persistente | `CherryPick/JanelaFila`, `FilaViewModel` | `Operacoes/CherryPick`, `CherryPick/` (`ServicoDaFila`, `ControleDaFila`, `AplicadorDaFila`) |

## Diff e conflitos

| Funcionalidade | App | Core |
|---|---|---|
| Diff local (todas, staging, área de trabalho), diff de commit e entre commits | `Modulos/Diff/JanelaDiff`, `ListaArquivos`, `Diff/Monaco/PainelMonaco` | `Diff/ServicoDiff`, `ConstrutorDiff`, `Codificacoes` |
| Diff local dos projetos marcados em abas | `Modulos/Diff/JanelaDiff.Projetos`, `JanelaPrincipal/ComandosDoProjeto` | `Diff/ServicoDiff` |
| Editor Monaco (WebView2 compartilhado, ponte C# ↔ JS, textos em português) | `Diff/Monaco/` (`AmbienteMonaco`, `PonteMonaco`), `GitStation.App/Monaco/` (`diff.js`, `conflito.js`, `blame.js`, `dist/`) | — |
| Prévia de imagem e avisos (binário, grande, sem WebView2) | `Diff/PainelPrevia` | `Diff/ServicoDiff` |
| Descartar alterações e excluir arquivo novo | `Diff/AcoesEmArquivosLocais` | `Diff/ServicoDiff` |
| Edição da área de trabalho e aplicação parcial (por trecho ou linhas) | `Diff/Monaco/PainelMonaco.Acoes`, `Diff/Monaco/MudancaMonaco` | `Diff/EdicaoDaPasta`, `Diff/ServicoDiff.Trechos` |
| Editor de conflito (três painéis) | `Diff/Conflito/JanelaConflito`, `Diff/Monaco/PainelConflitoMonaco` | `Diff/ServicoConflito`, `AnaliseConflito`, `ConflitoTexto`, `LadosConflito` |
| Alterações do commit no conflito de cherry-pick | `Diff/Conflito/JanelaAlteracoesDoCommit`, `Diff/Monaco/PainelMonaco` | `Diff/ServicoConflito.Abertura`, `AlteracoesDoCommitEmConflito` |
| Verificação e instalação do WebView2 | `App`, `Inicializacao/JanelaWebView`, `Inicializacao/InstaladorWebView` | — |
| Ferramenta externa de diff e conflitos com detecção de WinMerge e TortoiseGit | `Diff/JanelaDiff.Abertura`, `JanelaPrincipal/AcoesDoProjeto` | `Diff/RoteadorDeDiff`, `Diff/FerramentasExternasDeDiff`, `Diff/FerramentaPersonalizada` |

### Telas que usam o Monaco

`PonteMonaco` instala os atalhos **Ctrl+F**, **Ctrl+Mais**, **Ctrl+Menos** e **Ctrl+0** na janela. `Monaco/diff.js` oferece as mesmas ações com o foco no editor e trata **Ctrl+roda do mouse**. A busca usa o painel de texto usado por último. Com o foco no código, o Monaco recebe seus comandos de edição e seleção, como **Ctrl+A**. Novas telas que hospedem o editor herdam atalhos, tema e sintaxe pela mesma ponte.

| Tela e pontos de entrada | Painel | Recursos do fluxo |
|---|---|---|
| Diff local, projetos em abas, prévia do commit, revisão, comparação, stash e **Ver diff do arquivo** na busca do histórico | `JanelaDiff` → `PainelMonaco` | Navegação por mudanças, opções de visualização, histórico de linhas quando existe revisão; edição e staging conforme o escopo. Resultados da busca de alterações também têm navegação pelas ocorrências nas mudanças. |
| Histórico do arquivo e histórico das linhas selecionadas | `JanelaHistoricoDoArquivo` → `PainelMonaco` | Diff da revisão em leitura e histórico de linhas. |
| **Explorar repositório**, inclusive arquivo aberto por **Ctrl+P** | `JanelaExploradorGit` → `PainelArquivoMonaco` | Arquivo em leitura, busca de arquivos e histórico de linhas. |
| Blame | `JanelaBlame` → `PainelBlameMonaco` | Coluna de commits e acesso ao diff. |
| Resolver conflitos | `JanelaConflito` → `PainelConflitoMonaco` | Navegação por conflitos e edição do resultado. |

Os testes de busca rodam com WebView2 em `MonacoNoNavegadorTests.BuscaCompartilhada`, `BuscaDeArquivoNoExploradorTests` e `BlameEHistoricoDoArquivoTests`.

## Configurações, aparência e atualização

| Funcionalidade | App | Core |
|---|---|---|
| Janela de configurações (Git, caminhos, proteção, aparência, atalhos, ícones, SSH, regras de checkout) | `Modulos/Configuracoes/JanelaDeConfiguracoes`, `ConfiguracoesViewModel` | `Configuracoes/ConfiguracoesGerais`, `Repos/AmbienteSshConfigurado` |
| Importar e exportar configurações | `Configuracoes/PainelTransferencia`, `TransferenciaDeConfiguracoes` | `Armazenamento/` |
| Personalização (tema, cores, fontes, atalhos e ícones): seções Aparência e interface, Atalhos e Ícones das Configurações; o comando `personalizacao.abrir` (Ctrl+,) abre a seção Aparência | `Tema/`, `Icones/`, `Modulos/Personalizacao/` (`PainelDeAparencia`, `PainelDeAtalhos`, `AbaIcones`, `PersonalizacaoViewModel`) | `Personalizacao/` |
| Idioma da interface (português padrão e inglês) | `Localizacao/` (`Textos*.resx`, `Core/Localizacao/Mensagens*.resx`, `Core/Plural.cs`, extensão WPF `Texto` e lista de idiomas), `App.xaml.cs`, `Personalizacao/PainelDeAparencia` | `Personalizacao/PreferenciasDeAparencia.IdiomaDaInterface` |
| Identidade visual: logo e nome (`LogoGitStation`, `NomeGitStation`; arquivos em `docs/logo/`, um SVG só para os dois temas; o azul #4D8DFF e o roxo #A57AF0 do logo são os mesmos em todo lugar), cores da lateral azul-marinho (`Tema/CoresDaLateral.xaml`) e opção Lateral clara da Personalização, faixa do logo no topo das janelas, barra de título integrada | `Controles/LogoGitStation`, `Controles/FaixaDoLogo`, `Tema/CoresDaLateral.xaml`, `Personalizacao/AjusteDeDestaque`, `Controles/JanelaBase` + `ArrasteDoTitulo` | `Personalizacao/PreferenciasDeAparencia` (`LateralClara`) |
| Famílias de cor e Monocromático (id `grafite` = família Laranja; ids do Nacional removido abrem o Amarelo) e lateral escura no claro | `Tema/CatalogoDeTemas`, `Tema/DerivacaoDePaleta` (`LateralEscura`) | — |
| Tema e fonte do editor no Diff, no Conflito e na prévia do Explorador (temas GitStation, Acompanhar o app, Café, Dracula, Catppuccin, One Dark, GitHub, Solarized, Monokai; fonte monoespaçada instalada, tamanho e ligaduras), com prévia na Personalização | `Diff/Monaco/` (`TemasDoEditor`, `PaletaDoEditor`, `ServicoDoTemaDoEditor`), `Personalizacao/PreviaDoEditor`, `Personalizacao/FontesMonoespacadas` | `Personalizacao/PreferenciasDeAparencia` (`TemaDoEditor`, `FamiliaDoEditor`, `TamanhoDoEditor`, `LigadurasNoEditor`), `Personalizacao/FonteDoEditor` |
| Sobre e atualizações (Velopack, feed no GitHub) | `Modulos/Instalacoes/` (`SobreViewModel`, `PainelDeAtualizacoes`, `VerificacaoAutomatica`), aviso na janela principal | `Atualizacao/` (`ServicoDeInstalacoes`, `GerenteVelopack`, `OpcoesDeAtualizacao`, `OrigemGithubPorDownload`) |
| Inicialização, instância única, log em arquivo | `App.xaml.cs`, `ComposicaoDoApp`, `Inicializacao/` | `Inicializacao/` (`ArgumentosDoApp`, `IdentidadeDaInstancia`) |
| Catálogo de componentes e roteiros visuais (`--galeria`) | `Galeria/` | — |

## Herdado do Menage, sem uso no app

- `Repos/AmbienteSsh` (Pageant + TortoiseGitPlink e chave `~/.ssh/id_ed25519`): é o padrão do `AddGitStationCore`, mas o app troca por `AmbienteSshConfigurado`.
- Modo de atualização com origem própria (`ExibirOpcoesDeOrigem`, variáveis `GITSTATION_ORIGEM_ATUALIZACAO` e `GITSTATION_TOKEN_ATUALIZACAO`): o app sempre roda no modo GitStation, que usa o feed fixo de `distribuicao.json`.
