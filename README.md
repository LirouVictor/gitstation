# GitStation

Cliente Git para Windows x64 com dashboard de repositórios, checkout em lote, fila persistente de cherry-pick e diff integrado. Usa o Git do Windows. A interface usa WPF e o motor usa .NET 10.

## Instalação e atualização

1. Baixe `GitStationApp-win-Setup.exe` na [primeira release](https://github.com/LirouVictor/gitstation-releases/releases) e instale.
2. Nas próximas versões, clique em **Atualizar** no aviso do dashboard para baixar a release e reiniciar. Para consultar manualmente, use **Configurações → Atualizações → Verificar atualizações**.

Em **Configurações → Projetos → Gerenciar projetos**, use **Adicionar pasta** para cadastrar um repositório ou procurar repositórios nas subpastas. Use **Clonar** para baixar um repositório em uma pasta vazia ou **Inicializar** para criar um repositório Git em uma pasta local. O repositório aparece no dashboard após a operação.

Na mesma tela, selecione um ou mais repositórios com Ctrl ou Shift. No campo **Grupo**, digite um nome novo ou escolha um grupo existente e clique em **Adicionar ao grupo**. O grupo aparece na barra lateral, e os projetos mantêm seus outros grupos. Para agrupar durante a importação, escolha o grupo antes de clicar em **Adicionar pasta**.

No menu de cada projeto no dashboard, **Ver histórico de commits** abre uma vista de consulta sem os controles da fila de cherry-pick. Ela começa no histórico da branch atual com merges visíveis. Apague o escopo HEAD para mostrar todas as referências. Dê dois cliques em um arquivo para abrir seu diff ou selecione dois commits para compará-los. **Merge** mescla uma branch local na atual e **Reverter commit** cria um novo commit com as alterações inversas.

Em **Mais → Histórico dos projetos marcados**, cada projeto abre em uma aba com filtros próprios. Use **Lado a lado / abas** para exibir vários históricos. A aba ativa indica de qual projeto são os filtros no topo.

Use **Explorar repositório** no menu do projeto ou **Explorar commit** no histórico para navegar pelos arquivos de uma branch, tag ou commit sem mudar de checkout. Abra uma pasta com duplo clique ou Enter. Selecione um arquivo para ver sua prévia, o **Histórico do arquivo** ou o **Blame**. Para comparar, digite a outra revisão no campo ao lado de **Comparar arquivo**. O **Reflog** do projeto mostra as entradas recentes de HEAD e permite criar uma branch no commit escolhido.

No menu do projeto e no histórico, o reset para um commit oferece os modos soft, mixed e hard. O hard pede confirmação e guarda o commit anterior em uma branch de backup.

O diff local permite alternar entre **Todas as alterações**, **Somente staging** e **Somente área de trabalho**. O diff integrado mostra prévias PNG, JPEG e BMP lado a lado. No diff integrado, clique com o botão direito em um arquivo rastreado e use **Descartar alterações deste arquivo** para voltar à versão do último commit. A confirmação avisa o que será perdido. Para um arquivo novo não rastreado, use **Excluir arquivo novo** para enviá-lo à Lixeira do Windows.

Em **Commit**, confira os arquivos alterados e abra o diff de qualquer item antes de confirmar. Se um projeto estiver sem branch atual, informe uma nova branch para criar antes do commit. Arquivos novos entram no commit quando **Incluir arquivos novos** está marcado.

Em **Stash → Ver stashes / aplicar e manter**, selecione um stash para consultar os arquivos que ele guarda. Para reaplicar as alterações e preservar o stash, marque a entrada e use **Aplicar e manter**. **Stash pop** remove a entrada após uma aplicação bem-sucedida.

Na barra **Pull** ou no menu do projeto, **Pull com rebase** atualiza a branch pelo upstream e reaplica os commits locais. Guarde alterações locais antes de usar essa opção.

Quando um pull com rebase parar em conflito, use **Resolver depois** para deixar o rebase pausado. No menu do projeto, abra **Rebase em andamento** para resolver os conflitos e continuar. **Pular commit** e **Abortar rebase** pedem confirmação.

Para remotos GitHub por HTTPS, configure o Git Credential Manager do Git for Windows. Para SSH, use **Configurações → SSH**. Selecione **OpenSSH** ou **Plink (PuTTY / Pageant)** para usar uma chave .ppk sem o TortoiseGit. Se a chave tiver senha, carregue-a no Pageant primeiro. Salve e use **Testar acesso SSH** com a URL do repositório. O token de publicação das releases é exclusivo do GitHub Actions.

## Regras de checkout

Em **Configurações → Regras de checkout**, habilite **Alinhar dependências após checkout** e selecione as origens e o grupo de destino. A regra lê a propriedade do XML registrado no commit de cada origem participante. Por exemplo, em um POM cujo elemento raiz é `project`, use `pom.xml` e `properties/framework.version`. O valor deve corresponder a uma tag disponível localmente nos destinos. Use **Regra de checkout** na barra lateral para ligar ou desligar a regra sem apagar seus parâmetros.

Versões divergentes, tag ausente ou alterações locais em um destino impedem o alinhamento. A prévia confirma o checkout em detached HEAD antes de trocar os destinos.

## Desenvolvimento e releases

Use o SDK .NET 10 e `dotnet test Menage.sln -c Release`. Para empacotar localmente, execute `./publicar.ps1 -Versao 0.1.0`. Os pacotes ficam em `artifacts/releases`.

O repositório de código é privado. O workflow só publica os instaladores e o feed no repositório público de distribuição. Configure no repositório privado o secret de Actions `GITSTATION_RELEASE_TOKEN`, com um token granular limitado a `LirouVictor/gitstation-releases` e **Contents: Read and write**. Depois envie uma tag como `v0.1.0` para compilar, testar e publicar.
