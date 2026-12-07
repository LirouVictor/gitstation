<p align="center">
  <img src="docs/logo/logo_readme.png" alt="Logo do GitStation" width="128">
</p>

<h1 align="center">GitStation</h1>

<p align="center">Cliente Git para Windows feito para quem trabalha com vários repositórios e projetos ao mesmo tempo.</p>

<p align="center"><strong>Português</strong> · <a href="README.en.md">English</a></p>

O GitStation junta num painel só todos os repositórios que você acompanha: mostra a branch e a situação de cada um, roda Fetch, Pull, Checkout, Commit e Push em lote nos projetos marcados e abre histórico, diff, conflito e explorador de qualquer um deles sem sair do app. Usa o Git do Windows; a interface é WPF e o motor é .NET 10.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/principal-escuro.png">
    <img src="docs/imagens/principal-claro.png" alt="Tela principal com os projetos, grupos na lateral, barra de ações e painel Saída" width="860">
  </picture>
</p>

As imagens acompanham o tema do GitHub (claro ou escuro). As duas versões de cada tela estão em [`docs/imagens`](docs/imagens).

## Principais funções

- **Grupos e projetos.** Cadastre pastas, clone ou inicialize repositórios e organize-os em grupos na barra lateral. Um clique no grupo marca os projetos dele; a grade mostra branch, alterações, à frente/atrás do remoto e a versão (lida do `pom.xml`, `package.json` ou outro arquivo).
- **Operações em lote.** Fetch, Pull, Pull com rebase, Pull com stash, Checkout, Commit, Push e tags nos projetos marcados, com prévia, confirmação e o resultado de cada um no painel **Saída**. O **Pull com stash** guarda as alterações locais antes do pull e tenta restaurá-las depois. No **Commit**, **Fazer push em seguida** publica uma branch nova somente se **Publicar branch nova no origin** também estiver marcada. Caso contrário, o commit fica salvo localmente e a Saída explica por que o push foi pulado.
- **Branches.** Lista de branches locais com upstream e situação; checkout, merge, renomear e excluir pelo botão direito. Exclusão de branches e tags em massa, com sugestões enquanto você digita.
- **Histórico com grafo.** Commits da branch atual ou de todas as referências, com o grafo nas cores do logo, filtros por texto, autor, período e branch, branches que contêm cada commit e a comparação entre dois commits.
- **Diff e conflito no Monaco** (o editor do VS Code). Diff lado a lado ou em uma coluna, edição e staging por trecho, e resolução de conflito em 3 painéis: o seu lado e o que vem em cima, o resultado editável embaixo.
- **Cherry-pick.** Escolha commits de qualquer branch. Em **Aplicar agora**, deixe o destino vazio para usar a branch atual de cada projeto. Se usar **Adicionar à fila**, configure o destino na própria fila. A fila sobrevive ao fechamento do app e mostra o estado e as contagens. A branch de backup (`backup/cherry-*`) é apagada quando a fila termina em cada projeto com todos os commits aplicados ou pulados; fica se a fila for abortada ou algo falhar. Se houver conflito, **Recomeçar este commit** pede confirmação antes de descartar a resolução em andamento. A aplicação direta e o stash dos commits marcados mantêm o resultado no rodapé.
- **Explorador do repositório.** Navegue pelos arquivos de qualquer branch, tag ou commit sem fazer checkout, busque arquivos pelo nome ou por partes do caminho (Ctrl+P), veja o histórico do arquivo (seguindo renomes) e o blame.
- **Proteção de branches** e convenção de mensagem de commit, para não fazer push direto na branch errada.
- **Regras de checkout.** Depois de um checkout, alinha as dependências de outros projetos pela versão registrada no commit (por exemplo, a `framework.version` do `pom.xml`).
- **SSH.** OpenSSH ou Plink/Pageant com chave `.ppk`, com teste de acesso.
- **Temas claro e escuro**, famílias de cor e cor de destaque. O editor de código tem tema próprio (GitStation, Dracula, Catppuccin, One Dark, GitHub, Solarized, Monokai), fonte monoespaçada, tamanho e ligaduras.
- **Atalhos configuráveis** e paleta de comandos (Ctrl+K), que abre na barra de busca centralizada no topo da área de trabalho.
- **Atualizações:** ative a verificação automática em Configurações → Atualizações para receber um aviso quando houver versão nova. A instalação começa ao clicar em Atualizar.

## Telas

| | |
|---|---|
| **Histórico de commits**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/historico-escuro.png"><img src="docs/imagens/historico-claro.png" alt="Histórico de commits com grafo, detalhes e arquivos do commit" width="420"></picture> | **Diff**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/diff-escuro.png"><img src="docs/imagens/diff-claro.png" alt="Diff lado a lado no Monaco" width="420"></picture> |
| **Conflito em 3 painéis**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/conflito-escuro.png"><img src="docs/imagens/conflito-claro.png" alt="Resolução de conflito com os dois lados em cima e o resultado embaixo" width="420"></picture> | **Explorador do repositório**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/explorador-escuro.png"><img src="docs/imagens/explorador-claro.png" alt="Explorador com a árvore de arquivos e a prévia com sintaxe" width="420"></picture> |
| **Blame**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/blame-escuro.png"><img src="docs/imagens/blame-claro.png" alt="Blame com a coluna de commits e o código com sintaxe" width="420"></picture> | **Histórico do arquivo**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/historico-do-arquivo-escuro.png"><img src="docs/imagens/historico-do-arquivo-claro.png" alt="Commits de um arquivo e o diff do commit escolhido" width="420"></picture> |
| **Configurações**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/configuracoes-escuro.png"><img src="docs/imagens/configuracoes-claro.png" alt="Configurações na seção Aparência e interface" width="420"></picture> | |

## Instalação

1. Baixe `GitStationApp-win-Setup.exe` na página de [releases](https://github.com/LirouVictor/gitstation/releases) e execute.
2. Ative **Verificar atualizações automaticamente** em **Configurações → Atualizações** para receber o aviso na tela principal. Você também pode usar **Verificar atualizações** nessa mesma tela. Clique em **Atualizar** para instalar.

O **Histórico de versões**, na mesma tela, mostra as mudanças de cada versão no idioma da interface e pode ser consultado offline. As notas também estão no [CHANGELOG.md](CHANGELOG.md) (português) e no [CHANGELOG.en.md](CHANGELOG.en.md) (inglês).

Os dados do app (projetos, grupos, preferências) ficam em `%LOCALAPPDATA%\GitStation`, separados da instalação.

### Requisitos

- Windows 10 ou 11, 64 bits.
- [Git for Windows](https://git-scm.com/download/win) no PATH.
- Microsoft Edge WebView2 Runtime para o diff, o conflito e o blame (já vem no Windows 10 e 11). Sem ele, o app avisa e o diff pode abrir no TortoiseGit ou no WinMerge.
- O instalador é self-contained: não é preciso instalar o .NET.

## Como usar

### Projetos e grupos

Em **Configurações → Projetos**, use **Adicionar pasta** para cadastrar um repositório ou procurar repositórios nas subpastas. **Clonar** baixa um repositório numa pasta vazia e **Inicializar** cria um repositório numa pasta local.

**Pasta raiz…** escolhe uma pasta cujos repositórios entram no dashboard sozinhos: os das subpastas dela e os um nível abaixo (`raiz\projeto` e `raiz\cliente\projeto`). O app mostra a lista do que encontrou, toda marcada; os desmarcados ficam ocultos. Repositório novo nessa pasta aparece sem pedir nada. **Ocultos…** reabre a lista para mostrar ou esconder de novo, e **Remover projeto** num repositório da pasta raiz o põe entre os ocultos. A pasta raiz não cria grupos: os grupos são só os que você monta.

Na grade de projetos e no histórico, arraste os cabeçalhos para mudar a ordem das colunas e as divisórias para ajustar a largura. Cada tela lembra seu layout. No menu do cabeçalho, escolha **Restaurar colunas padrão** para desfazer esses ajustes.

Para mudar a ordem dos projetos, arraste a alça ao lado do nome até a posição desejada. A linha de destaque indica onde soltar. O menu **Posição na lista** também oferece comandos de movimento. Para recuperar a ordem original, escolha **Restaurar ordem dos projetos** no menu do cabeçalho.

A tela inicial também oferece **Adicionar pasta** e **Clonar repositório** quando o dashboard está vazio. Buscar projetos mantém a seleção do lote. Depois de um lote com falhas ou projetos não executados, **Marcar falhos e não executados** prepara a seleção para uma nova tentativa. A coluna **Rastreamento** mostra a divergência e sua dica identifica o upstream. A barra de ações avisa quando há projetos marcados fora da busca, e a dica do contador lista os alvos.

Na mesma tela, selecione um ou mais repositórios com Ctrl ou Shift, digite ou escolha um grupo em **Grupo** e clique em **Adicionar ao grupo**. Em **Configurações → Grupos** você cria, renomeia e edita os membros de cada grupo; excluir um grupo mantém os repositórios.

Na barra lateral, os grupos personalizados têm pontos coloridos conforme a paleta do tema. O ponto de **Sem grupo** é neutro. A **Saída** usa a cor de destaque nos comandos e cores de estado para sucessos, avisos e erros.

Na **Saída**, arraste para selecionar um trecho do log e copie com **Ctrl+C**. O botão **Copiar toda a Saída** copia o log completo.

Para mostrar a coluna **Versão**, selecione os projetos em **Configurações → Projetos** e abra **Fonte da versão**: `pom.xml` com `version` ou `properties/framework.version`, `package.json` com `version`, ou `VERSION` com a propriedade em branco para usar a primeira linha.

### Histórico de commits

O histórico mostra até 300 commits enquanto carrega os demais. O rodapé indica quando a consulta ainda está parcial. Ao terminar, o histórico reaplica o filtro atual a todos os commits do escopo.

No menu **⋯** ou no botão direito de cada projeto, **Ver histórico de commits** abre o histórico da branch atual com merges. Apague o escopo HEAD (ou use **Todas as referências**) para ver todas as branches. **Mais → Histórico dos projetos marcados** abre um histórico por projeto, em abas ou lado a lado.

Marque **Pesquisar em todos os projetos** para aplicar o texto da busca a todas as abas, respeitando o escopo e os demais filtros de cada projeto. Ao desmarcar, cada aba recupera seu texto de busca anterior.

**Buscar arquivo ou conteúdo…** consulta os projetos abertos no histórico. Use o nome do arquivo (inclusive sem extensão), o caminho a partir da raiz do repositório ou um texto nas linhas adicionadas ou removidas. Os dois filtros podem ser combinados, por exemplo `PedidoService.java` e `CalculaVerba`. O campo sugere os caminhos das revisões atuais dos projetos quando você começa a digitar. Arquivos antigos podem ser informados manualmente.

O padrão é **Branch atual** e **Últimos 90 dias**. **Todo o histórico** remove o limite de data e mantém o escopo escolhido. Em **Intervalo personalizado**, **De** e **Até** incluem os dias informados e qualquer uma das pontas pode ficar em branco. **Branches pelo nome** procura um trecho como `VENDAS` em branches locais e remotas já conhecidas, sem diferenciar maiúsculas de minúsculas. O GitStation consulta o histórico alcançável por essas branches.

Os resultados aparecem à medida que cada projeto termina. Cada projeto mostra até 100 commits ou 500 ocorrências de arquivo. Se atingir o limite, refine a consulta. **Ver diff do arquivo** carrega só o resultado escolhido e realça o texto nas linhas alteradas quando o diff usa o Monaco. As setas ao lado de **Ocorrência** percorrem as correspondências nos dois lados do diff, inclusive quando o texto aparece mais de uma vez na mesma linha.

O diff da busca abre em duas colunas para realçar também o texto removido. Se você mudar para uma coluna, as setas ainda levam ao trecho que contém a remoção.

- **Branches que contêm** lista as branches locais e remotas que alcançam o commit; **Referências na ponta** mostra branches e tags que apontam para ele. **Filtrar por branch** mostra o histórico da referência escolhida.
- A coluna **Grafo** liga cada commit aos pais. O ponto maior marca um merge, e a linha pontilhada indica um pai fora da vista.
- **Ver diff do commit** abre todos os arquivos do commit; dois cliques num arquivo abrem só o dele.
- Selecione dois commits com Ctrl+clique. **Comparar estados** mostra a diferença entre os arquivos nas duas revisões, inclusive em branches divergentes. **Comparar intervalo inclusivo** mostra o saldo entre o primeiro pai do commit inicial e o commit final. O intervalo exige que o primeiro seja ancestral do segundo e que o histórico local contenha a base.
- Selecione dois ou mais commits consecutivos da branch atual e clique em **Combinar commits…**. Revise a mensagem e os diffs dos arquivos do commit resultante. O app avisa sobre referências remotas conhecidas e commits posteriores que receberão novos hashes. A operação exige a área de trabalho limpa e histórico linear do primeiro commit selecionado até o HEAD, com o pai desse primeiro commit disponível. Antes da reescrita, cria uma branch em `backup/combinar-*`.
- O reset para um commit oferece soft, mixed e hard; o hard pede confirmação e guarda o commit anterior numa branch de backup.

### Diff e conflito

O diff integrado usa o Monaco. Imagens (PNG, JPEG, BMP) aparecem lado a lado. Binários e arquivos acima de 32 MB mostram o motivo. Em **Configurações → Git** você pode escolher **TortoiseGit** ou **WinMerge** para diffs individuais e conflitos.

Em qualquer tela que exiba texto no Monaco, use **Ctrl+F**, inclusive com foco na lista de arquivos ou de commits. Em comparações com vários painéis, a busca abre no último painel de texto usado. Com foco no código, **Ctrl+A** seleciona o texto do editor atual.

Marque os projetos na grade e use **Mais → Diff dos projetos marcados** para consultar as alterações locais com a ferramenta escolhida em **Configurações → Git**. O diff integrado exibe uma aba de leitura por projeto e lembra o arquivo selecionado em cada aba. Com TortoiseGit ou WinMerge, o GitStation abre a ferramenta para cada projeto marcado.

- **F7**/**Shift+F7** (ou Alt+setas) passam entre as mudanças e **Ctrl+Page Down**/**Ctrl+Page Up** entre os arquivos. Em **Exibir**: recolher trechos iguais, ignorar espaços, uma coluna e quebrar linhas.
- Na área de trabalho o lado direito é editável: **Ctrl+S** grava mantendo a codificação e o BOM. Em **Somente staging** ou **Somente área de trabalho**, **Adicionar à staging**, **Retirar da staging** e **Descartar trecho** agem nas linhas selecionadas ou na mudança atual.
- O diff local alterna entre **Todas as alterações**, **Somente staging** e **Somente área de trabalho**. O botão direito num arquivo descarta as alterações dele; arquivo novo vai para a Lixeira.
- Quando a branch tem uma chave de ticket, o formulário de commit preenche a mensagem com a chave seguida de um espaço, como em `VENDAS-123 Ajusta a tela`. Escolha **Somente staging** para commitar apenas o que já foi preparado, inclusive trechos de um arquivo. **Todos os versionados** prepara também suas alterações locais. **Incluir arquivos novos** inclui ainda os arquivos não rastreados. A lista da prévia acompanha a escolha.
- A prévia do commit mostra os nomes dos arquivos acima das pastas e agrupa a lista quando há arquivos de vários projetos. Selecione uma linha para **Ver diff**. Use as caixas de seleção para indicar os arquivos de **Ações dos marcados**.
- Em **Resolver conflitos**, o seu código fica em cima à esquerda, o que vem (a branch do merge, o cherry-pick ou o stash) à direita e o resultado editável embaixo. Os botões acima de cada conflito e na barra (**Alt+1**, **Alt+2**, **Os dois**) escolhem o lado. **Salvar e marcar resolvido** (Ctrl+S) confere o estado do arquivo e do repositório antes de gravar e fazer o `git add`. Se houver mudanças externas, recarregue o conflito antes de salvar.
- Arraste a divisória **Resultado** para mudar a altura dos painéis de conflito. Com a divisória em foco, as setas para cima e para baixo também ajustam a altura. Os painéis superiores comparam as duas versões do arquivo. O painel **Resultado** mostra o que será gravado.
- Nos painéis de conflito, a faixa vermelha na margem indica um conflito pendente. Amarelo marca substituições, laranja marca exclusões e verde marca adições. Use **Exibir → Só conflitos** para mostrar apenas os conflitos pendentes e as linhas de contexto.

### Explorador do repositório, histórico do arquivo e blame

Use **Explorar repositório** no menu do projeto ou **Explorar commit** no histórico. Escolha a branch, tag ou hash em **Revisão para navegar**: os arquivos mudam sem checkout. **Buscar arquivo** (Ctrl+P) sugere arquivos pelo nome ou por partes do caminho (ex.: `cherry/janela`). Cada sugestão mostra o nome acima da pasta. Passe o mouse para ver o caminho completo.

A prévia de texto usa o Monaco em modo de leitura, com a mesma busca do diff. Use **Ctrl+F** para buscar no conteúdo, **Enter** para a próxima ocorrência e **Shift+Enter** para a anterior.

Nas telas do Monaco, **Ctrl+Mais** e **Ctrl+Menos** ajustam a fonte, inclusive com foco na lista de arquivos ou de commits. **Ctrl+roda do mouse** também ajusta a fonte sobre o editor. **Ctrl+0** volta ao tamanho definido na Personalização.

Os editores preservam a posição de leitura ao mudar de tamanho. No diff, isso também vale ao alternar **Quebrar linhas**.

- **Histórico do arquivo** abre os commits que mexeram no arquivo, seguindo renomes, com hash, data, autor, mensagem e linhas adicionadas e removidas. Ao escolher um commit, o diff do arquivo naquele commit aparece embaixo. A tela mostra até 500 commits por vez. **Carregar anteriores** amplia a lista. Dali você abre o arquivo naquela revisão, o blame naquela revisão ou o commit inteiro.
- **Ver histórico das linhas selecionadas** fica no menu de contexto do texto no Explorador, nos diffs de revisões e no lado do último commit no diff local. Selecione um trecho e use a ação para acompanhar essas linhas a partir da revisão exibida no lado selecionado. Clique em um resultado para abrir o diff na alteração do trecho. Funciona com arquivos de texto em qualquer linguagem.
- **Blame** mostra o código com sintaxe, no tema e na fonte do editor, e uma coluna com um bloco por trecho de commit: hash, autor, data relativa e uma cor pela idade (mais quente, mais novo). Use **Ctrl+F** para buscar no código. Passe o mouse para ver a mensagem completa. Clique para abrir o diff do arquivo naquele commit (Ctrl+clique abre o commit inteiro).
- **Ver diff do arquivo** compara o arquivo com outra revisão, escolhida no campo ao lado.
- **Reflog** mostra as movimentações recentes de HEAD com data e hora. Use a busca e os filtros de operação e data para encontrar a entrada e, a partir dela, ver o diff ou criar uma branch.

### Operações em andamento, branches e stash

- No menu de um projeto ou na paleta Ctrl+K, **Corrigir último commit (amend)** abre a mensagem anterior e inclui as mudanças em staging. Se o commit aparece numa branch remota conhecida localmente, a prévia avisa sobre a reescrita. O amend fica no computador até você decidir publicar.
- **Gerenciar remotos** adiciona um remoto, renomeia um existente ou troca o primeiro endereço de fetch. Endereços adicionais e a URL de push explícita são preservados.
- **Reverter commit** pede o pai a preservar como base quando o commit é um merge. A prévia mostra o pai escolhido antes de criar o commit de reversão.

Quando um merge, rebase, cherry-pick ou revert para no meio, o menu do projeto mostra no topo **Resolver conflitos**, **Continuar**, **Pular este commit** e **Abortar** (os mesmos comandos estão na paleta Ctrl+K). **Resolver depois** deixa um pull com rebase pausado para continuar pelo menu.

**Branches locais…** lista as branches com upstream, situação e último commit; o botão direito faz checkout, merge, renomear, excluir, ver o histórico ou copiar o nome. **Stash → Ver stashes / aplicar e manter** mostra os arquivos do stash selecionado e abre diffs sob demanda. A lista abre com os mais recentes primeiro. Use o seletor para inverter a ordem e o campo de busca para filtrar por mensagem, projeto, referência ou hash. Aplique a entrada selecionada ou marque as caixas para aplicar várias de uma vez. O rodapé indica quantos stashes marcados ficaram fora da busca. O modo de abertura da lista define se o stash aplicado é mantido ou removido.

As prévias de push, exclusão e limpeza identificam as referências confirmadas. Se a ponta mudar, abra a prévia novamente. Quando uma operação guarda pendências automaticamente, a restauração tenta recuperar o staging junto com as alterações locais.

Na prévia do Push, cada projeto mostra a branch local, o destino no origin e a situação do envio. Os motivos para ignorar um projeto aparecem na própria lista. Marque **Publicar branches novas no origin** para incluir branches que ainda não existem no remoto. A opção **Forçar com --force-with-lease** permite reescrever a branch após confirmação. O push comum usa a ponta vista na prévia como trava e exige que ela seja ancestral do commit enviado.

**Git avançado** reúne três ferramentas. No **rebase interativo**, escolha ações por commit, ajuste a ordem e revise o plano. Você também pode começar em **Rebase a partir deste commit…** no histórico da branch atual. O painel do **bisect** acompanha o commit em teste e permite registrar o resultado enquanto permanece aberto. Em **Worktrees**, selecione uma pasta para abrir, bloquear, desbloquear ou remover conforme o estado dela.

### Aparência, atalhos e SSH

Em **Configurações → Aparência e interface** (Ctrl+,) escolha tema, família de cor, destaque, densidade e o editor de código (tema, fonte, tamanho e ligaduras). A prévia do editor passa para baixo das opções em janelas estreitas. As janelas abertas trocam na hora. O **Idioma** (português ou inglês) vale depois de reiniciar: o painel avisa e oferece **Reiniciar agora**. **Atalhos** e **Ícones** ficam nas seções seguintes.

Em **Cabeçalho de projetos**, escolha **Padrão** ou **Em uma linha**. O modo **Em uma linha** reúne o título, a seleção, as ações e a busca quando há espaço. Se a janela ficar estreita, as ações passam para baixo do título e da busca.

Para remotos HTTPS no GitHub, use o Git Credential Manager do Git for Windows. Em **Configurações → SSH**, **Configuração do Git** usa o cliente e as chaves que o próprio Git selecionaria. **OpenSSH** e **Plink (PuTTY / Pageant)** escolhem explicitamente o cliente para o GitStation. A escolha vale para todos os projetos. Use **Testar acesso SSH** com a URL de um repositório.

### Regras de checkout

Em **Configurações → Regras de checkout**, ligue **Alinhar dependências após checkout** e escolha as origens e um grupo ou projeto no campo **Destino**. A regra lê a propriedade do XML no commit de cada origem (ex.: `pom.xml` e `properties/framework.version`) e faz checkout, em detached HEAD, da tag com essa versão no destino escolhido. Versões divergentes, tag ausente ou alterações locais impedem o alinhamento.

### Importar e exportar configurações

**Configurações → Importar e exportar** salva num JSON as seções marcadas (projetos, grupos, fontes de versão, Git, regras de checkout, proteções, aparência, atalhos, temas e painéis). Na importação, o app mostra o que será substituído e guarda uma cópia das configurações anteriores em `%LOCALAPPDATA%\GitStation\backups`. Se uma gravação precisar substituir um JSON malformado, uma cópia permanece ao lado do arquivo, com o sufixo `.corrompido-<identificador>`. Credenciais, chaves SSH, caminhos de ferramentas, ícones locais e a fila de cherry-pick ficam no computador de origem.

## Compilar e testar

Precisa do [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) e do Git for Windows. O Monaco compilado (`src/GitStation.App/Monaco/dist`) é versionado, então Node não é obrigatório; com Node no PATH, o build recompila o editor quando um fonte de `Monaco/` muda.

```powershell
dotnet build GitStation.sln -c Release
```

```powershell
dotnet test GitStation.sln -c Release
```

`GitStation.Tests` (Core) leva alguns minutos porque roda o Git de verdade em repositórios descartáveis em `%TEMP%`; `GitStation.App.Tests` leva segundos. Avisos quebram o build (`TreatWarningsAsErrors`).

O CI do Windows roda nos pull requests e em `main`. Ele recompila e compara os arquivos em `Monaco/dist` antes de compilar e testar a solução.

Para rodar o app compilado: `src\GitStation.App\bin\Release\net10.0-windows\GitStation.exe`. Para testar sem mexer nos seus dados, use `--dados <pasta>`; `--galeria` abre o catálogo de componentes com dados de exemplo.

## Estrutura

```
src/
  GitStation.Core/      regras e Git (sem WPF): operações em lote, histórico, diff, projetos, configurações
  GitStation.App/       interface WPF: janelas por módulo em Modulos/, tema, controles e o Monaco (Monaco/)
  GitStation.TestKit/   repositórios descartáveis e falsos para os testes
tests/
  GitStation.Tests/     testes do Core (Git real em %TEMP%)
  GitStation.App.Tests/ testes da interface (WPF e Monaco num WebView2 fora da tela)
docs/                   mapa, arquitetura, restrições, logo e imagens do README
```

Onde fica cada tela e cada operação: [`docs/MAPA.md`](docs/MAPA.md). Contratos e como criar uma operação: [`docs/ARQUITETURA.md`](docs/ARQUITETURA.md). Armadilhas conhecidas: [`docs/RESTRICOES.md`](docs/RESTRICOES.md). Textos, idiomas e tradução: [`docs/TRADUCAO.md`](docs/TRADUCAO.md). Regras para quem contribui (pessoas e agentes): [`AGENTS.md`](AGENTS.md).

## Releases

`./publicar.ps1 -Versao X.Y.Z` gera os pacotes em `artifacts/releases`. Uma tag `vX.Y.Z` dispara o workflow `.github/workflows/release.yml`, que compila, testa e publica o instalador e o feed de atualização nas releases deste repositório, com o `GITHUB_TOKEN` do próprio workflow.

Antes de criar a tag, mova as notas de **Em desenvolvimento** para uma seção `## X.Y.Z - AAAA-MM-DD` no [CHANGELOG.md](CHANGELOG.md) e escreva a mesma seção, com a mesma data, em inglês no [CHANGELOG.en.md](CHANGELOG.en.md). Use subtítulos `###` como **Adicionado**, **Melhorado** e **Corrigido** (**Added**, **Improved** e **Fixed** no inglês), com itens iniciados por `- `. O workflow recusa a tag se faltar uma das duas e junta as duas línguas nas notas do GitHub e do pacote; o GitStation inclui o histórico completo e mostra o do idioma da interface.
