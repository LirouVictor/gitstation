# UI/UX do GitStation

## Uso e manutenção

Abra a raiz do repositório no agente. No Codex, invoque `$gitstation-ui-ux`. No Claude Code, use `/gitstation-ui-ux`. As duas entradas são versionadas no projeto. Atualize o fluxo neste guia e mantenha os dois `SKILL.md` iguais. O CI verifica essa igualdade.

## Criar ou ajustar uma interface

- Para qualquer funcionalidade, parta da tarefa que o usuário quer concluir. Represente os alvos como itens selecionáveis e exponha as ações no contexto desses itens. Quando a operação tiver ordem, opções ou consequências, use controles para montar e revisar a decisão sem exigir sintaxe de terminal. Por exemplo, no rebase interativo, mostre uma linha por commit com ação, controles de reordenação e acesso ao diff.
- Ao revisar um fluxo, percorra a tarefa inteira e procure escolhas repetidas, campos que exigem memorizar sintaxe e ações afastadas do item selecionado. Avalie se a alteração facilita concluir a tarefa, identificar as consequências e corrigir uma escolha antes de confirmar.
- Use o [mapa](MAPA.md) para localizar a tela e encontrar uma implementação análoga. Comece por [Tokens.xaml](../src/GitStation.App/Tema/Tokens.xaml), [DesignSystem.xaml](../src/GitStation.App/Tema/DesignSystem.xaml) e [Controles](../src/GitStation.App/Controles) para escolher os recursos. Use os valores e estilos definidos no XAML. Ao mudar um recurso compartilhado, confira também os outros controles e telas que o consomem.
- Preserve a densidade das grades e painéis, a hierarquia das ações e a leitura de textos longos. Em especial, confira a lateral recolhida e expandida, os nomes de projeto e branch e os indicadores de seleção e estado. Use `DynamicResource` para os papéis `Tema.*` que precisam acompanhar o tema e o escopo da lateral. Confira também as opções de aparência afetadas e o tema do editor quando houver Monaco.
- Preserve comandos, bindings, foco, navegação por teclado e virtualização. Em barras e menus, reutilize o catálogo para manter os comandos alinhados com a paleta Ctrl+K. Para animações, siga o padrão existente de opacidade e `RenderTransform`. Consulte as [restrições](RESTRICOES.md) antes de mexer na barra de título, em janelas do diff ou na integração com WebView2.
- Em operações Git, mantenha visíveis o alvo, a seleção, a prévia e os resultados. Preserve confirmações e revalidações. Histórico e cherry-pick compartilham janela e ViewModel. Qualquer ajuste na seleção, nos filtros ou na grade pede verificação dos fluxos afetados, incluindo a ordem usada pelo grafo.

### Acabamento antes de mostrar

Antes de entregar ou mostrar uma tela, capture-a e confira os pontos abaixo. Corrija o que encontrar sem esperar que o usuário aponte.

- Nenhum controle encosta na borda do cartão ou do painel que o contém. Barras embutidas, como a do diff, também precisam de margem interna.
- A seleção ou o hover com cantos arredondados não pode encostar no canto de um cartão quadrado. Dê margem à lista para não sobrar fundo nos cantos.
- Grupos de botões precisam de espaço visível entre si e em relação aos separadores. Botões do mesmo grupo também não ficam colados.
- Use cor só onde ela já tem significado no app, como nas etiquetas de estado e de ação, no tom da pílula e na borda do cartão no tom da etiqueta. Evite enfeites genéricos, como faixas ou palitos coloridos na lateral de cartões, gradientes, sombras fortes e emojis.
- Uma área de leitura importante, como o diff, não pode ficar espremida. Se a janela precisa dividir a largura, ofereça um jeito de ampliá-la.

Fork, GitKraken, GitHub Desktop, Rider, VS Code e Fluent Design servem como referências conceituais para densidade, grafos, painéis, editores e interação desktop. A UI/UX Pro Max, quando disponível no ambiente do agente, pode complementar as consultas sobre WPF e acessibilidade. Aplique as decisões ao design system e aos fluxos do GitStation.

## Auditar e validar

1. Defina a ação que o usuário precisa completar e os estados que podem afetá-la. Para cada achado, indique prioridade, tela, tema e estado, evidência observada e efeito na tarefa. Registre hipóteses como itens a verificar. Em pedidos de auditoria, entregue os achados para decisão antes de alterar a tela.
2. Compile em Release e use os roteiros do próprio aplicativo com dados de exemplo ou repositórios descartáveis. Por exemplo, a partir da raiz, rode a galeria da tela principal em uma pasta temporária exclusiva:

   ```powershell
   dotnet build GitStation.sln -c Release
   $capturas = Join-Path ([IO.Path]::GetTempPath()) "gitstation-principal-$([guid]::NewGuid())"
   Start-Process -FilePath '.\src\GitStation.App\bin\Release\net10.0-windows\GitStation.exe' `
       -ArgumentList @('--galeria-principal', ('"{0}"' -f $capturas)) -Wait -PassThru
   ```

   Use `--catalogo` para inspecionar os componentes, `--galeria <pasta>` para capturar seus temas e estados e `--galeria-cherry <pasta>` para exercitar histórico, fila e conflito. Confira os PNGs e, quando houver, o `verificacoes.txt` e o código de saída.
3. Para comparar uma alteração, capture a versão anterior e a versão ajustada em pastas diferentes. Compare a mesma tela com os mesmos dados, tema, dimensões e DPI. Na tela principal, confira pelo menos claro e escuro, lateral expandida e recolhida e a busca sem resultados. Acrescente estados de foco, seleção e desabilitado quando fizerem parte do pedido.
4. A galeria captura no DPI efetivo da janela. Exercite outras escalas e tamanhos separadamente quando relevantes. Os atalhos exercitados pelo catálogo e os eventos roteados têm cobertura diferente da interação com teclado físico. Verifique foco e atalhos fisicamente quando forem parte do objetivo. Uma sessão Windows bloqueada ou desconectada pode gerar PNGs transparentes. Confira a imagem antes de usá-la como evidência.
5. Em ajustes, rode os testes pertinentes em `tests/GitStation.App.Tests` e compare o comportamento dos estados afetados. Registre o que foi visto em capturas, o que foi exercitado por interação, o que passou nos testes e o que ficou pendente.
