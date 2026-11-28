# GitStation

Cliente Git para Windows x64 com dashboard de repositórios, checkout em lote, fila persistente de cherry-pick e diff integrado. Usa o Git do Windows. A interface usa WPF e o motor usa .NET 10.

## Instalação e atualização

1. Baixe `GitStationApp-win-Setup.exe` na [primeira release](https://github.com/LirouVictor/gitstation-releases/releases) e instale.
2. Nas próximas versões, clique em **Atualizar** no aviso do dashboard para baixar a release e reiniciar. Para consultar manualmente, use **Configurações → Atualizações → Verificar atualizações**.

Em **Configurações → Projetos**, use **Adicionar pasta** para cadastrar um repositório ou procurar repositórios nas subpastas. Use **Clonar** para baixar um repositório em uma pasta vazia ou **Inicializar** para criar um repositório Git em uma pasta local. O repositório aparece no dashboard após a operação.

Na mesma tela, selecione um ou mais repositórios com Ctrl ou Shift. No campo **Grupo**, digite um nome novo ou escolha um grupo existente e clique em **Adicionar ao grupo**. O grupo aparece na barra lateral, e os projetos mantêm seus outros grupos. Para agrupar durante a importação, escolha o grupo antes de clicar em **Adicionar pasta**.

Em **Configurações → Grupos**, você pode criar ou renomear um grupo, filtrar a lista de projetos e marcar ou desmarcar seus membros. Salve a edição no próprio painel. Excluir um grupo mantém os repositórios cadastrados. Para excluir o destino de uma regra de checkout ativa, troque o destino ou desative a regra primeiro.

Para mostrar a coluna **Versão**, selecione um ou mais projetos com Ctrl ou Shift em **Configurações → Projetos** e abra **Fonte da versão**. Informe o arquivo relativo ao repositório e a propriedade. Exemplos: `pom.xml` com `version` ou `properties/framework.version`, `package.json` com `version`, e `VERSION` com a propriedade em branco para usar a primeira linha. A lista de projetos mostra o arquivo, a propriedade e o valor registrado em HEAD. Deixe o arquivo vazio para limpar a configuração dos projetos selecionados.

No menu de cada projeto no dashboard, **Ver histórico de commits** abre uma vista de consulta sem os controles da fila de cherry-pick. Ela começa no histórico da branch atual com merges visíveis. Apague o escopo HEAD para mostrar todas as referências. Dê dois cliques em um arquivo para abrir seu diff ou selecione dois commits para compará-los. **Merge** mescla uma branch local na atual e **Reverter commit** cria um novo commit com as alterações inversas.

Em **Mais → Histórico dos projetos marcados**, cada projeto abre em uma aba com filtros próprios. Use **Lado a lado / abas** para exibir vários históricos. A aba ativa indica de qual projeto são os filtros no topo.

No histórico e no cherry-pick, **Branches que contêm** lista branches locais e remotas que alcançam o commit. **Referências na ponta** mostra branches e tags que apontam diretamente para ele. Digite ou selecione uma referência e use **Filtrar por branch** para ver seu histórico. Use **Ver diff** na linha do arquivo ou **Ver diff do commit** para revisar todos os arquivos do commit.

A coluna **Grafo** desenha as ligações de cada commit com seus pais. O ponto maior marca um merge, e uma linha pontilhada indica que o pai ficou fora da visualização.

Use **Explorar repositório** no menu do projeto ou **Explorar commit** no histórico. Escolha a branch, tag ou hash em **Revisão para navegar** e clique em **Navegar nesta revisão** para mudar os arquivos exibidos sem fazer checkout. Abra uma pasta com duplo clique ou Enter. Selecione um arquivo para ver sua prévia, o **Histórico do arquivo** ou o **Blame**. Para comparar apenas o arquivo selecionado, escolha outra revisão no campo ao lado de **Ver diff do arquivo**. O **Reflog** mostra as entradas recentes de HEAD e permite abrir o diff ou criar uma branch no commit escolhido.

No menu do projeto e no histórico, o reset para um commit oferece os modos soft, mixed e hard. O hard pede confirmação e guarda o commit anterior em uma branch de backup. Se houver um merge, rebase, cherry-pick ou revert pela metade, o reset oferece abortá-lo antes.

Quando um merge, rebase, cherry-pick ou revert fica pela metade (normalmente por conflito), o menu do projeto mostra no topo o submenu da operação em andamento: **Resolver conflitos**, **Continuar** (no merge, **Concluir o merge**), **Pular este commit** (exceto no merge) e **Abortar**. A paleta Ctrl+K tem os mesmos comandos para o projeto marcado.

**Branches locais…**, no menu do projeto ou no menu **Branch**, lista todas as branches locais com upstream, situação (à frente/atrás) e último commit. Clique com o botão direito numa branch para fazer checkout, mesclar na atual, renomear, excluir, ver o histórico ou copiar o nome; duplo clique faz checkout. **Excluir branches ou tags** tem um campo em que as sugestões de branch, `origin/branch` e tag aparecem enquanto você digita; Enter ou clique adiciona o nome como um chip, e dá para juntar vários.

O diff de texto usa o editor do VS Code (Monaco) e precisa do Microsoft Edge WebView2 Runtime, que já vem no Windows 10 e 11. Arquivos de imagem (PNG, JPEG, BMP) aparecem lado a lado; binários e arquivos acima de 32 MB mostram o motivo. Em **Configurações → Git**, escolha **TortoiseGit** ou **WinMerge** para que todos os diffs e a resolução de conflitos abram nessa ferramenta.

Na barra do diff, **F7** e **Shift+F7** (ou as setas) passam entre as mudanças, e **Ctrl+Page Down**/**Ctrl+Page Up** entre os arquivos. Em **Exibir**, ligue **Recolher trechos iguais**, **Ignorar espaços**, **Uma coluna** e **Quebrar linhas**; as escolhas ficam salvas. **Ctrl+F** busca no lado em foco. O diff marca blocos de código movidos. Mudanças só de fim de linha não aparecem no texto, mas são avisadas acima dele.

Em **Configurações → Aparência e interface → Editor de código** (Ctrl+,), escolha as cores e a fonte do código no diff, no conflito e na prévia de arquivos do Explorador do repositório. **GitStation** (padrão) e **Acompanhar o app** mudam junto com o tema claro ou escuro; **Dracula**, **Catppuccin** (Latte, Frappé, Macchiato e Mocha), **One Dark**, **GitHub**, **Solarized** e **Monokai** ficam fixos. A fonte é uma das monoespaçadas instaladas no Windows (Cascadia Mono por padrão; JetBrains Mono, Fira Code, Consolas e outras aparecem quando instaladas), com tamanho e ligaduras. A prévia ao lado mostra o resultado, e as janelas abertas trocam na hora. Tema, cores e atalhos valem assim que escolhidos; **Salvar** confirma e **Descartar alterações** volta ao que estava.

No **Explorador do repositório**, o campo **Buscar arquivo** (Ctrl+P ou Ctrl+F) sugere os arquivos da revisão aberta pelo nome ou por partes do caminho (ex.: `cherry/janela`); Enter abre a pasta do arquivo e mostra a prévia.

Em **Mais**, **Copiar patch** copia a comparação completa e **Abrir na linha…** abre a linha atual da área de trabalho no VS Code ou Notepad++ (o editor escolhido fica salvo).

Na área de trabalho, o lado direito é editável: **Ctrl+S** ou **Salvar** grava o arquivo mantendo a codificação e o BOM. Arquivo com fins de linha misturados abre só leitura. Em **Somente staging** ou **Somente área de trabalho**, **Adicionar à staging**, **Retirar da staging** e **Descartar trecho** agem nas linhas selecionadas ou na mudança atual.

O diff local permite alternar entre **Todas as alterações**, **Somente staging** e **Somente área de trabalho**. Clique com o botão direito em um arquivo rastreado e use **Descartar alterações deste arquivo** para voltar à versão do último commit. A confirmação avisa o que será perdido. Para um arquivo novo não rastreado, use **Excluir arquivo novo** para enviá-lo à Lixeira do Windows.

Em **Resolver conflitos**, o código atual fica em cima à esquerda, o que vem (branch mesclada, commit do cherry-pick ou stash) à direita, e o resultado editável embaixo. Os botões acima de cada conflito e na barra (**Alt+1**, **Alt+2**, **Os dois**) escolhem o lado, e a escolha pode ser trocada. **Ctrl+Z** desfaz. **Salvar e marcar resolvido** (**Ctrl+S**) grava o arquivo e faz o `git add`.

Em **Commit**, confira os arquivos alterados e abra o diff de qualquer item antes de confirmar. Se um projeto estiver sem branch atual, informe uma nova branch para criar antes do commit. Arquivos novos entram no commit quando **Incluir arquivos novos** está marcado.

Na lista de arquivos do **Commit** e no diff de **Todas as alterações**, marque arquivos individualmente ou use **Marcar todos** e **Marcar novos**. **Excluir novos** envia os não rastreados à Lixeira. **Descartar alterações** restaura os rastreados a partir de HEAD, incluindo a staging. Pelo histórico, use **Alterações locais** para acessar a mesma lista.

Em **Stash → Ver stashes / aplicar e manter**, selecione um stash para consultar os arquivos que ele guarda e abra o diff direto da lista. Para reaplicar as alterações e preservar o stash, marque a entrada e use **Aplicar e manter**. **Stash pop** remove a entrada após uma aplicação bem-sucedida. **Excluir stash** remove a entrada selecionada sem aplicar seus arquivos.

Na barra **Pull** ou no menu do projeto, **Pull com rebase** atualiza a branch pelo upstream e reaplica os commits locais. Guarde alterações locais antes de usar essa opção.

Quando um pull com rebase parar em conflito, use **Resolver depois** para deixar o rebase pausado. No menu do projeto, abra **Rebase em andamento** para resolver os conflitos e continuar. **Pular commit** e **Abortar rebase** pedem confirmação.

No menu de contexto do projeto, **Git avançado** reúne:

- **Rebase interativo** para editar o plano de um intervalo linear. Use `pick`, `edit`, `squash`, `fixup` ou `drop` e reordene as linhas antes de confirmar. A opção `edit` pausa a operação, que pode ser retomada em **Rebase em andamento**.
- **Bisect** para escolher uma revisão boa e uma ruim, testar as revisões intermediárias, marcar o resultado e encerrar voltando ao checkout inicial.
- **Worktrees** para listar, criar, bloquear, desbloquear ou remover pastas de trabalho vinculadas. A remoção exige uma worktree limpa, inclusive de arquivos ignorados.

Para remotos GitHub por HTTPS, configure o Git Credential Manager do Git for Windows. Para SSH, use **Configurações → SSH**. Selecione **OpenSSH** ou **Plink (PuTTY / Pageant)** para usar uma chave .ppk sem o TortoiseGit. Se a chave tiver senha, carregue-a no Pageant primeiro. Salve e use **Testar acesso SSH** com a URL do repositório. O token de publicação das releases é exclusivo do GitHub Actions.

## Regras de checkout

Em **Configurações → Regras de checkout**, habilite **Alinhar dependências após checkout** e selecione as origens e o grupo de destino. A regra lê a propriedade do XML registrado no commit de cada origem participante. Por exemplo, em um POM cujo elemento raiz é `project`, use `pom.xml` e `properties/framework.version`. O valor deve corresponder a uma tag disponível localmente nos destinos. Use **Regra de checkout** na barra lateral para ligar ou desligar a regra sem apagar seus parâmetros.

Versões divergentes, tag ausente ou alterações locais em um destino impedem o alinhamento. A prévia confirma o checkout em detached HEAD antes de trocar os destinos.

Para ver o que o Git executa em operações como **Criar tag em massa**, marque **Log detalhado** no painel **Saída**. O painel mostra os próximos comandos, o código de saída, a duração e as mensagens operacionais de cada repositório. A opção fica salva entre sessões.

## Importar e exportar configurações

Abra **Configurações → Importar e exportar**, marque as seções que deseja incluir e clique em **Exportar…** para salvar um arquivo JSON. É possível levar a lista de projetos, grupos e fontes de versão, preferências Git, regras de checkout, proteções, aparência, atalhos, temas e preferências dos painéis.

No destino, marque as seções, clique em **Importar…** e escolha o arquivo. O GitStation mostra quais seções serão substituídas. Feche e reabra o app para aplicar a importação. A cópia das configurações anteriores fica em `%LOCALAPPDATA%\GitStation\backups`, e o caminho exato aparece no painel **Saída**.

O arquivo inclui os caminhos cadastrados dos projetos. Confira esses caminhos se o outro computador usar pastas diferentes. Credenciais, chaves SSH, caminhos das ferramentas externas, ícones locais, arquivos dos repositórios e a fila de cherry-pick ficam no computador de origem.

## Desenvolvimento e releases

Use o SDK .NET 10 e `dotnet test GitStation.sln -c Release`. Para empacotar localmente, execute `./publicar.ps1 -Versao 0.1.0`. Os pacotes ficam em `artifacts/releases`.

As regras de desenvolvimento estão em `AGENTS.md`, e o mapa do código, a arquitetura e as armadilhas conhecidas, em `docs/`.

O repositório de código é privado. O workflow só publica os instaladores e o feed no repositório público de distribuição. Configure no repositório privado o secret de Actions `GITSTATION_RELEASE_TOKEN`, com um token granular limitado a `LirouVictor/gitstation-releases` e **Contents: Read and write**. Depois envie uma tag como `v0.1.0` para compilar, testar e publicar.
