# GitStation

Cliente Git para Windows x64 com dashboard de repositórios, checkout em lote, fila persistente de cherry-pick e diff integrado. Usa o Git do Windows. A interface usa WPF e o motor usa .NET 10.

## Instalação e atualização

1. Baixe `GitStationApp-win-Setup.exe` na [primeira release](https://github.com/LirouVictor/gitstation-releases/releases) e instale.
2. Nas próximas versões, o app avisa ao abrir. Em **Mais → Sobre / Atualizações**, escolha **Atualizar** para baixar a release e reiniciar. Você também pode clicar em **Verificar agora** nessa tela.

Em **Gerenciar projetos**, use **Adicionar pasta** para cadastrar um repositório ou procurar repositórios nas subpastas. Use **Clonar** para baixar um repositório em uma pasta vazia ou **Inicializar** para criar um repositório Git em uma pasta local. O repositório aparece no dashboard após a operação.

No menu de cada projeto no dashboard, **Ver histórico de commits** abre o histórico integrado. **Merge** mescla uma branch local na atual e **Reverter commit** cria um novo commit com as alterações inversas.

No menu do projeto e no histórico, o reset para um commit oferece os modos soft, mixed e hard. O hard pede confirmação e guarda o commit anterior em uma branch de backup.

No diff integrado, clique com o botão direito em um arquivo rastreado e use **Descartar alterações deste arquivo** para voltar à versão do último commit. A confirmação avisa o que será perdido.

Para remotos GitHub por HTTPS, configure o Git Credential Manager do Git for Windows. Para SSH, use a sua configuração Git/OpenSSH. O token de publicação das releases é exclusivo do GitHub Actions.

## Desenvolvimento e releases

Use o SDK .NET 10 e `dotnet test Menage.sln -c Release`. Para empacotar localmente, execute `./publicar.ps1 -Versao 0.1.0`. Os pacotes ficam em `artifacts/releases`.

O repositório de código é privado. O workflow só publica os instaladores e o feed no repositório público de distribuição. Configure no repositório privado o secret de Actions `GITSTATION_RELEASE_TOKEN`, com um token granular limitado a `LirouVictor/gitstation-releases` e **Contents: Read and write**. Depois envie uma tag como `v0.1.0` para compilar, testar e publicar.
