# GitStation

Cliente Git para Windows x64 com dashboard de repositórios, checkout em lote, fila persistente de cherry-pick e diff integrado. Usa o Git do Windows. A interface usa WPF e o motor usa .NET 10.

## Instalação e atualização

1. Baixe `GitStationApp-win-Setup.exe` na [primeira release](https://github.com/LirouVictor/gitstation-releases/releases) e instale.
2. Nas próximas versões, o app avisa ao abrir. Em **Mais → Sobre / Atualizações**, escolha **Atualizar** para baixar a release e reiniciar. Você também pode clicar em **Verificar agora** nessa tela.

## Desenvolvimento e releases

Use o SDK .NET 10 e `dotnet test Menage.sln -c Release`. Para empacotar localmente, execute `./publicar.ps1 -Versao 0.1.0`. Os pacotes ficam em `artifacts/releases`.

O repositório de código é privado. O workflow só publica os instaladores e o feed no repositório público de distribuição. Configure no repositório privado o secret de Actions `GITSTATION_RELEASE_TOKEN`, com um token granular limitado a `LirouVictor/gitstation-releases` e **Contents: Read and write**. Depois envie uma tag como `v0.1.0` para compilar, testar e publicar.
