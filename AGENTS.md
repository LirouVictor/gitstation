# GitStation — regras para agentes (Codex, Claude e outros)

Cliente Git para Windows x64 (WPF + .NET 10), substituto do TortoiseGit: dashboard de vários repositórios, operações em lote, histórico, cherry-pick com fila e diff integrado. Nasceu do Menage (base feita com colegas), sem os módulos que não eram de Git.

Responda em **português**, direto, dizendo o que foi feito e o que **não** foi verificado.

## Antes de mexer

1. Leia `docs/INDEX.md`. O mapa de onde fica cada coisa está em `docs/MAPA.md`, os contratos em `docs/ARQUITETURA.md` e as armadilhas conhecidas em `docs/RESTRICOES.md`. Varredura ampla do código é último recurso.
2. Antes de criar uma funcionalidade, ache a análoga e siga o mesmo molde. Operação Git nova: `src/GitStation.Core/Operacoes/Reset/ResetEmProjeto.cs` (um projeto) ou `Operacoes/Fetch/FetchEmLote.cs` (lote).
3. `git branch --show-current` e `git status` antes de assumir qualquer coisa.
4. Para criar, ajustar ou auditar uma interface WPF, use a skill `gitstation-ui-ux` e consulte `docs/UI-UX.md`.

## Compilar e testar

```powershell
dotnet build GitStation.sln -c Release
```

```powershell
dotnet test GitStation.sln -c Release
```

- SDK .NET 10. A distribuição é self-contained (quem instala não baixa nada).
- `GitStation.Tests` leva uns 7 minutos (testes de Git em repositórios reais em `%TEMP%`); `GitStation.App.Tests`, uns 2 minutos.
- O JavaScript do Monaco tem testes próprios: `node --test "tests/Monaco/*.test.mjs"` (usa o `node_modules` do Monaco: `npm ci --ignore-scripts` em `src/GitStation.App/Monaco`; também roda no CI).
- Avisos são erros (`TreatWarningsAsErrors` + analisadores): o build quebra por estilo, não só por compilação.
- Não diga que passou sem ter rodado. Diga o que foi só compilado e o que não foi clicado no app.

## Regras que não podem ser quebradas

1. **Testes de Git só em repositórios descartáveis** (`RepositorioDescartavel.Criar()`, em `%TEMP%`). Nunca escreva nos repositórios reais do usuário.
2. **Git só pelo `IGit`/`GitArgs`**, nunca string montada à mão. Revisão, branch ou URL vinda do usuário vai depois de `--end-of-options` ou de `Caminhos(...)` (que põe `--`), para não virar opção do git.
3. **Operação destrutiva revalida o estado antes de executar** (HEAD, branch, status, hash do stash) e recusa se mudou desde a prévia. Reset hard guarda o commit anterior em `backup/reset-*`.
4. **O Core não conhece WPF.** Nada de `MessageBox` ou janela no Core: use `IServicoDeDialogos`, `IServicoDeJanelas`, `IProgresso`.
5. **Dados do usuário** em `%LOCALAPPDATA%\GitStation`, por `Armazenamento<T>`. Nunca ao lado do exe.
6. **Não publique release** (tag `v*`) sem pedido explícito: a tag dispara o workflow que publica para todos.
7. Toda funcionalidade nova ou correção vem com teste.

## Padrão de código

- C# 12 enxuto: `record`, construtores primários, nullable ligado, namespace por arquivo (`file_scoped`).
- Arquivo até ~300 linhas, método até ~40. Lógica de negócio no Core, nunca no code-behind nem no ViewModel.
- `Resultado<T>`/`Erro` (causa, explicação, ação sugerida) em vez de exceção para falha esperada.
- Operação em lote herda `OperacaoEmLote<TOpcoes, TResultado>`: validar, prévia, confirmar, executar por projeto, resumo. Não escreva `try/catch` nem progresso na operação: o fluxo e os decoradores já fazem.
- Comandos entram no catálogo (`ICatalogoDeComandos`): a barra de pílulas, o menu e a paleta Ctrl+K leem a mesma lista.
- Nomes em português, como o resto do código (`ExecutarEmProjeto`, `ResultadoDoProjeto`).
- Comentário só para o que o código não diz (por que, restrição, armadilha).
- Desempenho da interface: listas e grades virtualizadas; animação por `RenderTransform`/opacidade e por tempo, nunca layout por quadro.

## Arquivos

- Fontes em **UTF-8**, a maioria com quebra **LF**. `.md` novo nasce em LF. Confira com `git diff --stat` que só as linhas alteradas aparecem.
- Não refatore fora do escopo. Limpeza pequena no arquivo que você já toca, sim.
- Descobriu uma restrição ou armadilha? Registre em `docs/RESTRICOES.md` antes de terminar.
- Criou, removeu ou mudou de lugar uma tela, operação ou módulo? Atualize a linha dele em `docs/MAPA.md` no mesmo commit. Ajuste de layout, texto ou correção não entra no mapa.
- Arquivo não rastreado pelo git é local de quem está na máquina: não entra em documento nem em commit.

## Commits e releases

- Um assunto por commit, com mensagem que diga o que mudou. Evite commits enormes misturando funcionalidades.
- Release: `./publicar.ps1 -Versao X.Y.Z` gera os pacotes localmente em `artifacts/releases`. A tag `vX.Y.Z` no GitHub dispara `.github/workflows/release.yml`, que testa, empacota e publica nas releases do próprio repositório.
- Antes de criar a tag, registre as mudanças em `CHANGELOG.md` (português) **e** em `CHANGELOG.en.md` (inglês), na seção `## X.Y.Z - AAAA-MM-DD` com a mesma data nos dois. O workflow recusa a release se faltar uma delas e junta as duas nas notas da release e do pacote de atualização (português, `### English`, inglês); o histórico de versões do app mostra a do idioma da interface. O `HistoricoDeVersoesTests` confere que os dois arquivos têm as mesmas versões e datas.
- Mudança ainda sem versão vai em `## Em desenvolvimento` (português) e `## In development` (inglês), no topo; o app e o workflow ignoram essas seções. Ao lançar, troque o título pela linha `## X.Y.Z - AAAA-MM-DD` nos dois.
- Em ambos os changelogs, agrupe todas as notas sob `### Novo`, `### Melhorado`, `### Corrigido` (em inglês, `### New`, `### Improved`, `### Fixed`), nessa ordem e apenas quando houver itens. Separe mudanças de categorias diferentes em bullets próprios. Antes do commit e da tag, compare os dois idiomas com a estrutura da versão 0.3.6 e confira que nenhum bullet ficou solto logo abaixo do cabeçalho da versão.
- Escreva as notas do changelog sem negrito. O histórico de versões do aplicativo usa texto simples.
- Antes de anunciar uma release, confirme que `https://github.com/LirouVictor/gitstation/releases/latest/download/releases.win.json` lista o pacote `Full` de `GitStationApp` com a versão nova: é o que o atualizador lê (`OrigemGithubPorDownload`). Instalações até a 0.2.19 ainda usam a listagem da API (`/repos/LirouVictor/gitstation/releases?per_page=10&page=1`); se a versão não aparecer lá, veja a entrada do atualizador em `docs/RESTRICOES.md`.
