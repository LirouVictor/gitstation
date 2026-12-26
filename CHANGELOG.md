# Histórico de versões do GitStation

## 0.3.13 - 2026-12-25

### Novo

- Tema Café, claro e escuro, no app e no editor de código. Os dois são escolhidos separadamente.

### Melhorado

- O histórico de commits mostra os primeiros commits mais cedo e não trava a janela ao abrir vários projetos lado a lado.
- O diff abre muito mais rápido quando uma linha alterada fica ao lado de um grande bloco de linhas novas e mantém o destaque exato dos caracteres alterados.
- Fechar um arquivo com comparação demorada não atrasa mais o arquivo seguinte.
- A situação dos grupos na barra lateral acompanha a leitura dos projetos, sem esperar o último terminar.
- O cherry-pick exige Git 2.45 ou mais recente. Com uma versão anterior, o app avisa na abertura e recusa o cherry-pick antes de mudar a fila ou o repositório.

### Corrigido

- Com o idioma em inglês, a fila de cherry-pick, o histórico do arquivo, o reflog, os nomes dos temas do editor e outros pontos do app ainda mostravam textos em português.

## 0.3.12 - 2026-12-21

### Melhorado

- Na barra lateral recolhida, um ponto verde indica quando o Fetch automático ou as regras de checkout estão ativos.
- Comparar branches fica no menu Branch da barra de ações.
- O histórico de commits carrega novas páginas sem reler as anteriores, filtra sem travar a janela e desenha o grafo mais rápido quando há muitas branches em paralelo.
- A janela de cherry-pick lê até dois históricos por vez e dá prioridade à aba aberta.
- O diff abre cada arquivo com menos processos do Git e não trava a janela ao ignorar espaços, editar ou desfazer em arquivos grandes.
- A grade de projetos mostra cada projeto assim que ele é lido e procura worktrees sem travar a janela.
- A Saída acompanha operações longas sem travar a janela.

## 0.3.11 - 2026-12-19

### Novo

- Criar branch permite sobrescrever uma branch local com confirmação e backup local temporário, mantido em caso de falha.
- Criar uma branch a partir de outra branch ou tag aplica as regras de checkout aos projetos relacionados.
- Redimensione as listas de commits e arquivos no histórico e pesquise commits no histórico de um arquivo.
- Pesquise arquivos alterados na lateral do diff e veja as contagens de linhas adicionadas e removidas por arquivo.

### Melhorado

- O diff de texto e o resolvedor de conflitos usam o mesmo motor de comparação de linhas do TortoiseGitMerge.
- Os avisos das operações Git aparecem em cartões compactos que acompanham o tema, com um ícone para identificar o resultado.
- Minimize as janelas de rebase interativo e resolução de conflitos para consultar outros históricos de commits.
- O diff e o resolvedor incluem ajuda sobre comandos e cores, com realce mais visível ao navegar pelas alterações. No resolvedor, há setas separadas para alterações e conflitos.

### Corrigido

- Rebase aceita bases como `origin/release`, e o checkout encontra a branch local mesmo após removerem a referência remota.
- O campo da pasta sugerida para worktrees está alinhado com os demais campos da aba Git.
- Os botões da barra do resolvedor quebram linha quando falta espaço, evitando sobreposição.

## 0.3.10 - 2026-12-17

### Novo

- A janela Comparar branches permite pesquisar branches locais e remotas, inverter os lados, fazer Fetch e abrir o diff dos commits exclusivos. Acesse pelo menu do projeto, barra, Ctrl+K ou Branches locais.

### Melhorado

- Commit e Amend incluem somente os arquivos marcados. Descartar atua na linha selecionada.
- O tema claro GitStation voltou ao fundo branco com botões e seleções em tons de azul. A nova família GitStation Solarized oferece uma versão clara com fundo creme, botões em tons de areia e seleção em pêssego e uma versão escura em azul-petróleo.

### Corrigido

- Os editores Monaco deixam de cobrir os diálogos e os detalhes de exclusão de branches e tags quebram linha.

## 0.3.9 - 2026-12-17

### Melhorado

- Na tela de Commit, marque Nova branch para criar uma branch a partir do HEAD atual de cada projeto com arquivos no commit, mesmo quando já existe uma branch ativa.

- A família Monocromático oferece temas claro e escuro com cores para alterações e estados. O tema claro GitStation usa fundo creme no aplicativo e no editor padrão.

### Corrigido

- A janela de diff volta a abrir com o tamanho, a posição e a maximização que tinha ao fechar.

## 0.3.7 - 2026-12-16

### Melhorado

- A tela de Commit tem a caixa Amend do último commit. Com um projeto marcado, ela traz a mensagem do último commit e inclui os arquivos da pasta conforme o escopo escolhido, sem precisar passar pela staging. Sem arquivos, corrige só a mensagem. Se o commit já está no remoto, a tela avisa e desliga o push em seguida. O Amend… do menu do projeto abre essa mesma tela.
- As janelas (histórico, diff, conflito, configurações e as demais redimensionáveis, além da principal) reabrem com o tamanho, a posição e a maximização de quando foram fechadas. Se o monitor onde estavam não existir mais, abrem centralizadas no principal.
- O aviso de alterado, atenção ou aguardando fica logo depois do nome do projeto na grade, e não mais solto perto do botão de ações. Em nome longo, o nome é cortado com reticências e o aviso continua visível.

### Corrigido

- No diff com arquivos marcados, clicar em outro arquivo não trocava o diff: ficava no primeiro.

## 0.3.6 - 2026-12-16

### Novo

- O botão Processos mostra operações Git em andamento e conflitos por projeto, inclusive nos projetos fora da busca. A grade destaca arquivos em conflito. O botão indica a prioridade por cor e mostra um resumo ao passar o mouse.
- O aviso de WebView2 ausente pode ser dispensado permanentemente e não aparece enquanto a ferramenta externa configurada estiver disponível. A instalação também fica em Configurações > Git.

### Melhorado

- A escolha do diff agora tem duas opções, GitStation (interno) e Ferramenta externa. O GitStation reconhece WinMerge e TortoiseGit pelo executável e aceita argumentos opcionais para outros programas.
- O comando Corrigir último commit passou a se chamar Amend.

### Corrigido

- Stash apply e pop abrem o resolvedor quando há conflitos e mantêm a entrada na lista. O diff permite descartar arquivos em conflito com confirmação.

## 0.3.4 - 2026-12-16

### Novo

- Em Aplicar patch, cole o texto ou abra um arquivo .patch ou .diff. Confira as alterações por arquivo e escolha onde aplicá-las. Se o patch não encaixar diretamente, a prévia indica quando é possível usar o merge em três vias.
- Quando um git am para em conflito, o GitStation identifica a operação e oferece os comandos do próprio git am.

### Melhorado

- Configurações > Caminhos ganhou o editor que abre as worktrees: o caminho do executável (com Escolher…) e os argumentos, com {pasta} no lugar da pasta. Vazio, continua o VS Code; sem nenhum editor, abre a pasta. Vale para Abrir no editor na grade e na janela Worktrees, para "Depois de criar" e para o lote. Um executável que não existe é recusado ao salvar, e se ele sumir depois o app avisa em vez de abrir outro editor.
- O cartão Esquecidos da lateral recolhe pelo cabeçalho (fica lembrado) e, recolhido, mostra só o resumo, como "12 branches · 16 stashes". Expandido, lista os 5 projetos com stash mais antigo e "+N mais" mostra o resto ali mesmo.

### Corrigido

- Ao restaurar a janela minimizada, a grade não pisca mais com uma barra de rolagem horizontal que fazia as linhas saltarem.
- Clicar na etiqueta de worktrees da grade não recolhia as linhas das worktrees. Agora recolhe e expande, e o estado fica lembrado por projeto ao reabrir o app.

## 0.3.3 - 2026-12-16

### Novo

- Worktrees: as pastas de trabalho extras de um repositório aparecem logo abaixo dele na grade, recuadas e com as mesmas colunas, e não contam como projetos. Na linha do principal, uma etiqueta azul com a quantidade recolhe e expande essas linhas. A worktree criada fora do app aparece sozinha no Atualizar status; uma pasta de worktree cadastrada ou achada na raiz vai para baixo do principal, e se o principal não está no app ela fica solta com "worktree de X" e a opção de adicionar o principal.
- Janela Worktrees (menu do projeto, Git avançado > Worktrees): lista com etiquetas (principal, pasta não encontrada, alterados, bloqueada, operação pela metade) e, ao lado, a pasta, a branch, o rastreamento, de onde a branch foi criada, o último commit e os arquivos alterados. Dali dá para abrir a pasta, o editor, o terminal, o diff, o commit e o histórico, bloquear com motivo, remover e limpar o registro das worktrees cuja pasta foi apagada, com prévia.
- Nova worktree: nova branch, branch existente (as abertas em outra pasta aparecem desabilitadas e as remotas criam a local rastreando) ou commit/tag. A pasta sugerida segue o padrão de Configurações > Git, a validação diz na hora se a pasta serve, os arquivos que o git ignora (como .env) podem ser copiados e a escolha fica lembrada por projeto. O rodapé mostra o comando git que vai rodar, e dá para escolher o que fazer depois de criar.
- Remover worktree mostra antes o que tem na pasta (alterados, não versionados, commits não enviados, operação pela metade). As alterações vão para um stash por padrão ou são descartadas; a branch pode sair junto, com os commits que só ela tinha guardados em backup/worktree-<nome>. Na hora de remover, o app confere a pasta de novo e cancela se algo mudou.
- Em lote: Nova worktree nos projetos marcados (mesma branch em todos, base por projeto) e Remover as worktrees marcadas (sempre guardando as alterações num stash).
- Checkout de uma branch que já está aberta em outra worktree é pulado com aviso, e o app oferece ir para essa worktree. A tela de Branches ganhou a coluna Aberta em e, no botão direito, ir para a worktree, removê-la junto com a branch ou criar uma worktree da branch. O histórico mostra um ícone nas branches abertas em outra pasta e tem "Nova worktree a partir daqui…".
- Fetch em vários projetos roda uma vez só por repositório quando o principal e as worktrees dele estão marcados.

## 0.3.2 - 2026-12-15

### Melhorado

- O Diff dos projetos marcados ganhou as mesmas ações do diff de um projeto: em cada aba dá para marcar todos e usar Descartar…, com as marcações separadas por aba.
- Na grade de projetos, a caixa de marcar e a alça de arrastar dividem a mesma coluna, e o botão de ações do projeto fica à direita do nome; os dois só aparecem com o mouse sobre a linha. O ícone de alterações ou de erro vem depois do nome e só ocupa espaço quando existe, e os nomes ficam alinhados com o nome do grupo.
- No painel Atividade, duplo clique ou Enter numa linha abre o Log daquela operação (um clique só seleciona). A coluna Operação mostra o ícone da operação na cor da pílula dela, o resultado vem numa etiqueta colorida (Concluído, Aviso, Falha, Não executado) e os títulos das colunas têm o fundo do cabeçalho da grade.

### Corrigido

- Branches para limpar com centenas de branches deixava o app com a CPU cheia e a limpeza não abria. A verificação dos commits que só existem em cada branch agora é feita numa passada só: com 300 branches, a prévia abre em menos de um segundo.

## 0.3.1 - 2026-12-15

### Melhorado

- Três opções de Layout da tela de projetos agora valem sempre e saíram da Personalização: linhas detalhadas (pasta sob o nome do projeto e a coluna Último commit), o painel de atividades por repositório e a busca única no topo, que filtra os projetos e lista os comandos que batem (Ctrl+K e Ctrl+F levam a ela). Quem tinha alguma delas desligada passa a ver a tela com as três.
- A pasta deixou de ser coluna: o item Pasta do menu do cabeçalho da grade mostra ou esconde a pasta embaixo do nome do projeto.
- A grade de projetos mostra só o que pede atenção: a Situação fica vazia quando o repositório está limpo, o Rastreamento fica vazio quando está em dia e o ícone no começo da linha só aparece com alterações, operação em andamento ou erro. A dica da Situação continua dizendo "limpo", e antes da primeira leitura a célula mostra "lendo…".
- A alça de arrastar o projeto só aparece com o mouse sobre a linha, como o botão de ações.
- A tela de projetos não tem mais a linha do título "Projetos". O contador de marcados fica na linha das ações quando ali cabe sem tirar o nome delas (ou quando elas já estão só com ícone). Com isso, a opção Cabeçalho de projetos saiu da Personalização.
- O cartão Atividade da lateral saiu: as operações ficam no painel Atividade, embaixo da grade.
- Enquanto a Atividade não tem nenhuma operação, o painel inferior abre recolhido e a grade fica com o espaço. A primeira operação abre o painel; abrir ou recolher à mão continua valendo.
- Novo cartão Esquecidos na lateral, que só aparece quando há algo esquecido. A linha Branches para limpar conta as branches locais cujo upstream foi apagado no remoto e os backups do app com 30 dias ou mais; clicar abre a limpeza só com elas, e as que têm commits que não estão em nenhuma outra branch, tag ou remoto vêm desmarcadas e com aviso. Abaixo, cada projeto com stash guardado mostra quantos são e a idade do mais antigo, o mais antigo primeiro; clicar abre os stashes do projeto. A leitura vem da pasta .git, junto da atualização de status, sem comando git a mais.
- Em Alterações locais, os botões Excluir novos e Descartar alterações viraram um só, Descartar…, que age sobre os marcados: arquivo alterado volta ao último commit e arquivo novo vai para a Lixeira. A confirmação mostra as duas listas separadas. O menu Ações dos marcados do formulário de commit mudou do mesmo jeito.

### Corrigido

- A grade de projetos cabe na janela a partir de uns 1280 px de largura, com os cabeçalhos inteiros. Antes, abaixo de uns 1400 px, ela passava da área, a barra de rolagem horizontal cobria a última linha e o Último commit ficava cortado.

## 0.3.0 - 2026-12-14

### Novo

- A vista Atividade do painel inferior tem um botão para limpar a lista. Ele pede confirmação e remove também o histórico salvo. As operações que ainda têm projetos para retomar ficam, a não ser que você marque a opção para removê-las também.

### Melhorado

- Fetch, Pull e Push dos projetos marcados rodam até 4 projetos ao mesmo tempo. Com 12 repositórios e 1 s de latência por conexão, o Fetch caiu de 17 s para 4,5 s, o Pull de 15,5 s para 4,2 s e o Push de 22 s para 9,4 s (média de duas medições). Pull com rebase, checkout, commit e as demais operações continuam um projeto por vez.
- No lote em paralelo, a barra de status mostra quantos projetos terminaram e quantos estão em andamento. Cada linha da Saída diz de qual projeto é, a saída de um comando não se mistura com a de outro e, no Log, as linhas de cada projeto ficam juntas. O resumo segue a ordem dos projetos.
- Pedidos de senha ou credencial nunca abrem dois ao mesmo tempo: o primeiro projeto de cada servidor roda sozinho e, depois que ele dá certo, os demais daquele servidor seguem juntos.
- Durante uma operação, a barra de status esconde a versão do git, o SSH e a pasta dos projetos para dar espaço ao progresso e aos botões. Uma pasta muito longa aparece cortada, com o caminho inteiro na dica.
- Ao fechar uma janela grande, como o histórico de um repositório com dezenas de milhares de commits, o GitStation devolve a memória ao Windows em poucos segundos, em vez de mantê-la ocupada com o app parado.

### Corrigido

- Cancelar agora encerra o git de todos os projetos em andamento e não fica preso quando um processo filho do git demora a terminar.

### Removido

- Saiu a opção Densidade (Confortável/Compacta) de Aparência e interface. Na janela principal ela quase não mudava nada, e nas outras janelas desalinhava as pílulas em relação aos campos e botões. A interface fica sempre com as medidas da Confortável.

## 0.2.52 - 2026-12-14

### Melhorado

- O painel inferior tem um seletor fixo de vistas (Saída ao vivo, Atividade e Log). O seletor e o botão de recolher ficam no mesmo lugar nas três vistas, e os botões têm o mesmo tamanho.
- Os consoles da Saída e do Log têm cantos arredondados, como o resto da interface.
- O seletor de escopo do histórico usa a mesma moldura dos outros seletores.

### Corrigido

- O contorno de foco só aparece quando se navega pelo teclado. Botões, chips, Log detalhado e cabeçalhos de grupo não ficam mais destacados depois de um clique de mouse.

## 0.2.51 - 2026-12-13

### Melhorado

- As grades usam cabeçalhos neutros em claro e escuro. No histórico de commits, o menu do cabeçalho também permite ocultar colunas.
- Configurações informa quando a personalização foi gravada e quando há alterações que precisam do botão Salvar.
- Históricos curtos de arquivo dão mais espaço ao diff.

## 0.2.50 - 2026-12-13

### Adicionado

- A opção GPU no processo do navegador, em Configurações > Git, reduz de 34 a 75 MB a memória usada com diffs abertos, sem perder fluidez. Ela vem desligada e vale ao reabrir o GitStation.

### Corrigido

- Quando o editor de diff ou de conflito para, o aviso "O editor parou" aparece em vez de ficar escondido atrás da área vazia.
- Salvar depois de uma queda do editor, ou quando ele não responde, termina com um aviso de que nada foi gravado, em vez de ficar esperando para sempre. Apertar Ctrl+S e o botão juntos salva uma vez só.
- Minimizar ou restaurar uma janela de diff depois de uma queda do editor não mostra mais erro.
## 0.2.49 - 2026-12-12

### Melhorado

- O editor de conflitos pode exibir Minha branch, Base e Commit lado a lado, com rolagem sincronizada, divisórias arrastáveis e o resultado editável embaixo.
- Em cherry-picks, a opção Origem das linhas distingue o que veio do commit, o que já estava na base e o que foi removido. Passe o mouse sobre uma linha para consultar o commit, o autor e o assunto.
- Alterações do commit abre uma comparação de leitura entre a base do cherry-pick e o commit recebido para o arquivo em conflito.
- Limpar seleção usa um botão discreto no cabeçalho de grupos da barra lateral.

## 0.2.48 - 2026-12-11

### Melhorado

- Aplicar agora no cherry-pick aceita deixar Destino vazio em detached HEAD e aplica os commits diretamente no HEAD atual.
- Buscar commit nos projetos abre os resultados em uma tabela e avisa quando recorre às referências locais por falha na atualização remota.
- O painel de atividades reúne os resultados recentes e oferece filtros por projeto e situação.
- As ações da decisão de conflito, do painel de atividades e da Saída usam as pílulas e as cores do GitStation.

## 0.2.47 - 2026-12-11

### Adicionado

- A opção Mostrar painel de atividades por repositório exibe o resultado dos lotes, filtros e ações por projeto. Abrir log mostra o log do lote selecionado, que continua disponível com o resumo após reiniciar.
- A grade mostra o PR aberto, os checks e a situação da revisão para branches rastreadas no GitHub quando o GitHub CLI está autenticado.
- A confirmação de commit em lote mostra quantos projetos e arquivos entram no escopo escolhido e quais projetos ficam de fora.

## 0.2.46 - 2026-12-10

### Melhorado

- Históricos grandes de commits usam menos memória ao carregar e montar o índice de busca.
- As abas do diff dos projetos marcados restauram a posição de rolagem de cada arquivo.
- A consulta de alterações em modo somente leitura pula o cálculo de assinaturas de descarte.
- O envio dos textos do diff ao Monaco evita cópias intermediárias grandes.

### Corrigido

- Uma instância iniciada com uma pasta de dados explícita usa um perfil do WebView2 separado.

## 0.2.45 - 2026-12-10

### Adicionado

- A lista de conflitos exporta uma cópia do arquivo da pasta de trabalho com os marcadores do Git e as edições salvas.

### Corrigido

- O histórico aberto recarrega o projeto após um reset soft, mixed ou hard bem-sucedido.
- A rolagem no editor de conflitos acompanha os três painéis, inclusive ao rolar o resultado.
- O editor interno de conflitos abre o conteúdo da pasta de trabalho, preservando os blocos marcados pelo Git e as resoluções parciais já salvas.

## 0.2.44 - 2026-12-08

### Corrigido

- Fechar a janela de histórico ou cherry-pick permite liberar da memória a lista de commits e os índices da janela.
- Fechar a fila de cherry-pick libera o modelo e os controles da janela.
- Fechar o histórico encerra seus diffs explicitamente, liberando as referências do tema e respeitando edições pendentes.
- Ao fechar Configurações, o painel de Aparência para de receber alterações de preferências.
- O cache de ícones descarta as imagens que deixaram de estar configuradas.

### Alterado

- O histórico carrega os commits recentes primeiro e busca os mais antigos ao rolar. Os filtros pesquisam todo o escopo e o mapa de branches é montado sob demanda.
- O diff de revisões verifica o tamanho dos arquivos antes de ler seu conteúdo.
- A grade reaproveita o último commit e a versão quando o HEAD e a fonte correspondente são os mesmos.
- As janelas se redesenham inteiras ao terminar de abrir. A janela de histórico chegava a aparecer com partes faltando, que só surgiam ao passar o mouse.

## 0.2.42 - 2026-12-08

### Adicionado

- O menu do cabeçalho da grade de projetos oculta e mostra colunas. Nas linhas detalhadas, a opção Pasta põe a pasta embaixo do nome do projeto.
- Os grupos da lateral mudam de ordem arrastando (com uma linha que mostra onde entram) ou por "Mover para cima" e "Mover para baixo" no botão direito. A grade agrupada e Configurações > Grupos seguem a mesma ordem; "Sem grupo" e "Todos os projetos" ficam fixos.

### Alterado

- A coluna Versão só aparece quando há uma fonte de versão configurada; vazia, ela apertava a coluna Situação.
- O cabeçalho das grades vai até a borda, por cima da barra de rolagem, num tom só.
- Com a busca única, "Atualizar status" fica ao lado da busca, só com o ícone. Com a barra flutuante, a linha do título some e a Saída não passa mais por baixo da barra de status.
- O botão ⋯ da linha de projeto fica centralizado e só aparece com o mouse em cima da linha.
- No conflito em lote, as decisões ficam uma por linha, com a mesma largura, e o botão de abortar vem por último e separado. A dica diz que fechar a janela ou apertar Esc tem o mesmo efeito de abortar.
- Os botões de ação perigosa (como Excluir e Abortar) têm texto branco em todo o app.
- Buscar commit, cherry-pick a partir do histórico ou por nome, adicionar à fila e a lista de tags divergentes leem vários commits num processo git só, e não um por commit: com 30 commits, de cerca de 2,3 s para 0,13 s.
- "Ver branches que contêm" no histórico responde na hora, com as branches que a grade já leu.

### Corrigido

- A tela de branches não mostra mais a lista do projeto anterior ao trocar de projeto, e as sugestões de destino do cherry-pick não se repetem a cada recarga.

## 0.2.41 - 2026-12-08

### Adicionado

- No rebase interativo, o plano aceita commits de outra branch ou tag: "Inserir commit…" (na barra e no botão direito) sugere os commits recentes que a branch não tem, e no texto do plano vale "pick" com o hash, a branch ou a tag. O commit entra como um cherry-pick, mostra de onde veio e sai do plano pelo Delete. Merge e commit que já está na branch são recusados com o motivo.
- "Cancelar agora" na barra de status durante uma operação: interrompe o git do projeto atual (como um Ctrl+C no terminal) e não começa os próximos. Se o git interrompido deixar o index.lock, o app o remove. "Parar após o projeto atual" continua lá quando há outro projeto depois deste.

### Alterado

- Os diálogos de lote (como o Commit), os ícones da Personalização e o Sobre têm uma rolagem só: a lista ocupa o espaço que sobra, sem barra dentro de barra.
- O título das janelas fica alinhado com o conteúdo.

### Corrigido

- Com a barra de ações flutuante ligada, a grade deixava uma faixa vazia entre o último projeto e a Saída mesmo sem projeto marcado. O espaço da barra agora só é reservado quando ela aparece.
- No rebase interativo, trocar entre commits que mudam o mesmo arquivo não trocava o diff, que ficava o do commit anterior.
- No histórico dos projetos marcados, "Pesquisar em todos os projetos" aplicava a branch só ao projeto da aba atual. Agora a branch, a busca, o autor e as datas valem para todos os projetos, e o projeto que não tem a branch mostra "Branch não encontrada" e diz qual branch falta.
- O ícone de "Explorar commit", "Abrir no Explorador", "Abrir arquivo nesta revisão" e "Explorar repositório" aparecia torto. Agora é uma folha com lupa.

## 0.2.40 - 2026-12-08

### Alterado

- No rebase interativo, o diálogo do primeiro commit diz que entram no plano o commit escolhido e todos os que vieram depois, até o HEAD.
- Na tela do rebase interativo, os botões da barra ficaram mais espaçados e ganharam um ícone na cor da ação, e, na coluna "Como fica", o commit que muda ganha a borda na cor da etiqueta. A barra do diff (Exibir, Mais e a navegação) ganhou margem dentro do painel.
- Botão "Ampliar diff" no rebase interativo: recolhe a lista do plano e o "Como fica" para o diff ocupar a largura da janela, e "Mostrar o plano" volta ao normal.

### Corrigido

- A atualização pelo app não instalava e dizia que "uma janela ficou aberta", mesmo só com a janela principal e as Configurações abertas: a própria tela que mostrava o download impedia o fechamento. Agora ela fecha junto, e, se outra janela não fechar (um diff ou conflito com edição, por exemplo), o aviso diz qual é e oferece "Instalar mesmo assim".

## 0.2.39 - 2026-12-07

### Adicionado

- Rebase interativo novo, numa janela só. O plano lista cada commit com a ação numa etiqueta colorida (Manter, Reword, Editar, Squash, Fixup, Descartar, Exec e Break), que se troca pelos botões, pelo botão direito ou pela letra (P, R, E, S, F, D, X, B). A ordem muda arrastando, com Subir e Descer ou com Alt+setas, com vários commits selecionados de uma vez, e Desfazer e Refazer (Ctrl+Z e Ctrl+Y) valem para tudo. Ao lado ficam a mensagem do commit (editável no Reword e no Squash), os arquivos e o diff no editor, e a coluna "Como fica" mostra os commits finais com a mensagem já montada.
- Aba "Texto do plano": o arquivo do rebase para editar à mão. Ao voltar para a lista, o texto é conferido, e um erro aponta a linha, com o botão "Ir para a linha".
- O rebase roda passo a passo ("Passo 3 de 7"). No Editar, ele para e mostra as mudanças do commit no editor, que dá para alterar e gravar; depois é "Salvar no commit e continuar", "Seguir sem alterar" ou "Abortar". No conflito, o resolvedor abre por cima, com Blame dos dois lados. Break e comando que falha também param com a explicação. Se o app fechar no meio, abrir o rebase de novo volta na parada.
- Antes de começar, o app cria um backup local da branch (desmarcável), que só vai ao origin com a opção marcada. Commits "fixup! …" e "squash! …" já entram organizados (autosquash, desmarcável), e um aviso mostra quando os commits já estão no origin e o envio vai pedir push forçado.
- No histórico, o botão direito num commit tem "Editar mensagem…", "Squash com o anterior…" e "Descartar commit…", que reescrevem só aquele commit por um formulário curto, com backup, e "Rebase interativo a partir daqui…". A opção "Revisar no rebase completo" abre o plano montado na janela inteira.

### Melhorado

- A busca de projeto e a busca única ficaram mais leves ao digitar. A grade filtra numa pausa da digitação (150 ms), e não a cada tecla, e só tira ou devolve as linhas que mudam, em vez de refazer a grade inteira. A lista de comandos da busca única continua respondendo na hora, e Enter aplica a busca na hora. Com 50 projetos, cada tecla custava de 34 a 98 ms (picos de até 900 ms) e agora custa de 2 a 22 ms.

### Corrigido

- Tag que mudou de commit no origin não fica mais para trás em silêncio. O git nunca move uma tag local que já existe ("would clobber existing tag"): o Fetch com tags agora termina com aviso, e não com erro, mostrando a tag, o commit local e o do origin (hash, data e assunto), e as branches vêm normalmente. A nova ação Atualizar tags divergentes (Ferramentas, menu do projeto e paleta) lista as tags que divergem, com uma caixa por tag, e leva só as marcadas para o commit do origin, uma por vez. A tag local antiga fica em backup/tag-*, só neste computador (a menos que você marque enviar o backup), e se a tag mudou de novo desde a prévia nada é alterado. No checkout ou no alinhamento por tag, se a tag local diverge do origin, o app pergunta se usa a do origin (com backup) ou mantém a local.
- Fechar o app no meio da leitura dos projetos encerra o git que estava lendo. Antes ele seguia rodando por alguns instantes com a pasta do projeto em uso, e nesse tempo o Windows não deixava apagar nem renomear a pasta.

## 0.2.38 - 2026-12-07

### Adicionado

- Blame e Histórico do arquivo no editor de conflito, em cada painel de cima: o da esquerda mostra o lado atual (HEAD) e o da direita, o commit que está entrando (no merge, no rebase e no cherry-pick). As janelas abrem por cima do editor, sem precisar sair do conflito. Se o arquivo não existe num dos lados, os botões daquele lado ficam desativados e a dica diz por quê.

### Melhorado

- As caixas de marcar commits no histórico e no cherry-pick usam o visual do tema, igual à grade da tela principal, em vez da caixa branca do Windows, e marcam com um clique só. Antes, numa linha não selecionada, o primeiro clique só selecionava a linha.
- A janela de conflito lista os arquivos com o caminho e uma etiqueta do tipo de conflito (alterado dos dois lados, criado dos dois lados etc.), em vez da saída do git status. Os arquivos que já não estão em conflito aparecem no fim, como "sem conflito".
- A interface em português usa só "merge" em todos os textos (por exemplo, "Conflito no merge de develop em feature").
- Nova opção Busca única no topo, em Configurações, Aparência, Layout da tela de projetos (desligada por padrão). Ligada, um campo só no topo da tela, com respiro, junta a paleta de comandos e a busca de projeto: digitar filtra a grade e lista embaixo os comandos que batem; Ctrl+K e Ctrl+F levam a ele, Enter executa o comando escolhido e Esc limpa. O Atualizar status vira só o ícone, ao lado do título Projetos.
- A fila de cherry-pick apaga sozinha a branch de backup (backup/cherry-*) quando termina, em cada projeto em que todos os commits foram aplicados ou pulados. Se a fila for abortada, algo falhar ou a branch tiver mudado de commit, o backup fica, e o resumo diz por quê. Antes o backup ficava para sempre.
- Trocar de arquivo no editor de conflito ficou bem mais rápido. Antes cada troca rodava uns 20 comandos do git, um depois do outro, e levava de 1 a 2 s em classes grandes; agora são 6 comandos em duas rodadas, e o arquivo aparece completo em cerca de meio segundo, mesmo com 10 mil linhas.

### Corrigido

- Na grade da tela principal, a linha clicada (ou aberta pelo menu do botão direito) ficava com o mesmo fundo azul das linhas marcadas, mesmo com a caixa desmarcada. Agora a linha atual não tem fundo: o azul fica só para as marcadas, o realce aparece só com o mouse por cima e, pelo teclado, a linha atual ganha o contorno de foco. Clicar na caixa de outra linha também a torna a atual.
- Excluir e Limpeza de branches mandavam a branch de backup para o origin quando apagavam a branch lá. Agora o backup fica só neste computador, também quando a branch existia só no origin (a cópia sai do commit remoto). Para enviar, marque "Enviar o backup também para o origin". Os outros backups (reset, combinar commits, fila de cherry-pick) já eram só locais.
- Instalar uma atualização fecha antes o diff, o resolvedor de conflito e as Configurações pelo caminho normal, então eles perguntam sobre o que não foi salvo. Antes o app fechava direto e as edições se perdiam.
- A coluna Versão da tela principal aparecia quase preta no tema escuro. Agora usa a cor de texto secundário do tema, também com os projetos agrupados.

## 0.2.37 - 2026-12-07

### Adicionado

- Pasta raiz em Configurações > Projetos: o app lista os repositórios que achou nas subpastas dela e um nível abaixo, todos marcados. Os desmarcados ficam ocultos, e repositório novo na pasta aparece sozinho. Ocultos… reabre a lista.
- README em inglês, com capturas da interface em inglês.

### Melhorado

- Confirmações que apagam, descartam ou abandonam algo mostram o botão Confirmar em vermelho.
- O histórico de versões aparece no idioma da interface, e as notas da release vêm em português e em inglês.
- O aviso de branches protegidas consulta os projetos em paralelo.
- O git roda com mensagens em inglês, para que conflitos e erros sejam reconhecidos do mesmo jeito em qualquer instalação.

### Corrigido

- Remover projeto num repositório da pasta raiz ou de uma pasta de busca o deixa oculto. Antes ele voltava na leitura seguinte.
- Falha numa tarefa disparada por botão, menu ou atalho aparece na tela, em vez de ficar só no log.
- Interface em inglês: a data do histórico de commits não é mais cortada, e o aviso de conflito no resultado e a ficha do blame saem traduzidos.

### Removido

- A pasta raiz não separa mais os repositórios em web, framework e pda nem cria grupos: os grupos são só os que você monta. Grupo antigo que recebia projetos sozinho passa a ter esses projetos na lista, e o catálogo anterior fica em projetos-backup.json.

## 0.2.36 - 2026-12-07

### Adicionado

- Interface completa em inglês: telas, menus, avisos, resultados das operações e mensagens de erro. Escolha o idioma em Configurações > Aparência e interface.
- Ao trocar o idioma, as Configurações avisam que ele vale depois de reiniciar e oferecem Reiniciar agora, com o aviso nos dois idiomas.

### Melhorado

- Datas e números aparecem no formato regional do Windows.
- As contagens concordam com a quantidade nos dois idiomas ("1 arquivo", "3 arquivos").

### Corrigido

- O menu Mais da barra de ações flutuante escondia os últimos itens quando faltava espaço na tela. Agora os menus rolam.

## 0.2.35 - 2026-12-06

### Adicionado

- Opção Outros grupos na linha em Configurações > Aparência: o projeto que está em mais de um grupo ganha uma etiqueta ao lado do nome com os outros grupos dele (por exemplo, "também em Web"). Desligada por padrão.

### Melhorado

- A barra de ações flutuante fica sempre numa linha só. As ações que não cabem vão para o topo do menu Mais e voltam para a barra quando a janela alarga.
- Na lateral, todos os grupos com os projetos inteiramente marcados aparecem selecionados, e a contagem de um grupo marcado em parte fica em destaque.

## 0.2.34 - 2026-12-05

### Melhorado

- O foco do teclado aparece com um contorno nítido no cabeçalho de grupo da grade e nos itens da lateral (grupos, Atividade, cartões e ícones da lateral recolhida), igual ao das pílulas.
- Leitores de tela anunciam os grupos, a Atividade, as Configurações e os ícones da lateral recolhida como botões com nome, e podem acioná-los.
- Com a lateral recolhida, a dica do Fetch automático mostra quanto falta para o próximo.
- Com as linhas detalhadas, a coluna Projeto ficou mais larga para o nome não cortar.
- A barra de ações flutuante esmaece as linhas que passam por baixo dela.

## 0.2.33 - 2026-12-05

### Adicionado

- Opções de layout da tela de projetos em Configurações > Aparência, todas desligadas por padrão: barra de ações flutuante que aparece ao marcar projetos, grade agrupada por grupo com cabeçalhos que recolhem e expandem, linhas detalhadas com a coluna Último commit e a Saída recolhida numa faixa com o resumo da última operação e o botão Abrir log.
- A lateral mostra a saúde de cada grupo (limpos, alterados e com atenção), a atividade da sessão (clicar numa operação abre a Saída nela) e o tempo até o próximo fetch automático.

### Corrigido

- O fetch automático segue o intervalo de Configurações > Git (antes era sempre de 5 minutos) e recomeça a contagem quando o intervalo muda, sem reiniciar o app.

## 0.2.32 - 2026-12-04

### Melhorado

- Excluir arquivos novos e descartar alterações em lote ficou muito mais rápido: o status é lido uma vez por repositório e a Lixeira recebe todos os arquivos numa única operação.
- Criar branch, checkout, rebase e cherry-pick fazem um único fetch (branches e tags juntos) em vez de dois.
- As prévias de commit e push consultam até seis projetos ao mesmo tempo.

### Corrigido

- Os botões de ação do histórico de commits não ficam mais encostados quando quebram em duas linhas.

## 0.2.31 - 2026-12-04

### Adicionado

- Combinar commits consecutivos pelo histórico, com edição da mensagem, revisão dos arquivos e diff por arquivo.
- Busca na lista de stashes e ordenação por data, com os mais recentes primeiro por padrão.
- Opção para verificar atualizações ao ativar, ao abrir o GitStation e a cada seis horas enquanto estiver aberto.

### Corrigido

- O cabeçalho da grade acompanha a cor de destaque ao trocar de tema.

### Melhorado

- A tradução para inglês cobre mais telas, menus, a situação dos projetos na grade e os formulários das principais operações Git.

## 0.2.30 - 2026-12-04

### Adicionado

- Corrigir último commit (amend) para um projeto, com mensagem anterior, prévia do staging e aviso quando o commit aparece em referências remotas conhecidas.
- Gerenciar remotos para adicionar, renomear e alterar o endereço de fetch de um remoto.
- Reverter merge com escolha explícita do pai usado como base.
- Seletor de idioma em Configurações, com português e uma prévia do inglês.

### Corrigido

- O diff local limpa a prévia ao descartar a última alteração e seleciona um arquivo restante quando houver.
- O histórico de versões mostra as notas antigas sem os marcadores de negrito.

### Melhorado

- O histórico principal mostra os primeiros commits enquanto carrega o restante da consulta.
- A grade atualiza primeiro os projetos que participaram da operação e depois confere os demais.
- A prévia em inglês inclui os controles do diff e do editor de conflitos, além dos menus e avisos do Monaco.

## 0.2.28 - 2026-12-03

### Corrigido

- Diff dos projetos marcados respeita a ferramenta escolhida em Configurações. Com TortoiseGit ou WinMerge, abre o diff de cada projeto marcado.
- Commit com push só publica branches novas quando Publicar branch nova no origin estiver marcada. Sem essa autorização, mantém o commit local e explica por que pulou o push.
- A busca de alterações com período exato avisa quando a versão do Git é anterior à 2.37.
- O Monaco aceita mensagens de desfazer, refazer, escolher e salvar antes da criação do diff.

### Melhorado

- A documentação descreve o nome temporário e a URL que o hook `pre-push` recebe no Git antigo.
- A release executa as mesmas conferências do CI de `main`, incluindo o bundle do Monaco, as cópias da skill e os testes. O teste de histórico de linhas aguarda a abertura do menu do editor.

### Removido

- Removidos o cartão Instalações anteriores da tela Sobre / Atualizações e a detecção de instalações antigas.

## 0.2.27 - 2026-12-03

### Corrigido

- Com foco no código do Monaco, Ctrl+A seleciona todo o texto do painel ativo, inclusive no Explorador do repositório.
- Removida a barra de busca e tamanho da fonte do Monaco. Ctrl+F, Ctrl+Mais, Ctrl+Menos e Ctrl+0 continuam disponíveis pelo teclado.

## 0.2.26 - 2026-12-03

### Adicionado

- Diff dos projetos marcados no menu Mais, com uma aba por projeto e seleção de arquivo lembrada em cada aba.
- Busca no texto e controles de tamanho da fonte na barra compartilhada do Monaco, incluindo as prévias do histórico do arquivo e das linhas.

### Melhorado

- O painel Saída permite selecionar e copiar trechos do log com Ctrl+C.
- Ctrl+Mais, Ctrl+Menos e Ctrl+0 ajustam a fonte do Monaco mesmo quando o foco está na lista de arquivos ou de commits.

### Corrigido

- O formulário de commit sugere a chave do ticket da branch seguida de um espaço.

## 0.2.25 - 2026-12-03

### Adicionado

- Histórico das linhas selecionadas no lado do último commit no diff local.

### Corrigido

- O menu de contexto do editor integrado carrega os comandos em português.
- A publicação de branches novas começa desmarcada no formulário de Push.
- O push usa um destino temporário com uma única URL quando o Git não tem suporte a limpar a lista de endereços do remoto.

## 0.2.24 - 2026-12-03

### Adicionado

- Histórico das linhas selecionadas em arquivos de texto no Explorador e nos diffs de revisões, com o diff posicionado na mudança ao escolher um commit.

### Melhorado

- O diff aberto pela busca no histórico tem contador e setas para percorrer as ocorrências do texto nas linhas alteradas.

### Corrigido

- O fechamento do diff e do Explorador devolve o foco ao GitStation antes de fechar a janela para evitar que outro aplicativo apareça por um instante.

## 0.2.23 - 2026-12-03

### Adicionado

- Busca por arquivo e texto nas linhas alteradas dos projetos do histórico, com filtros de período e escopo, resultados progressivos e realce no diff integrado.
- Sugestões de caminhos de arquivo, intervalo de datas personalizado e busca nas branches que contêm um trecho do nome.

## 0.2.22 - 2026-12-02

### Melhorado

- O rebase interativo pode começar no histórico. O plano tem controles para reordenar commits, escolher ações, ver diffs e conferir quais commits serão combinados.
- O bisect mantém o commit em teste, o diff, as respostas e o resultado em um painel que pode ficar aberto enquanto você testa.
- Worktrees permite abrir, bloquear, desbloquear e remover a pasta selecionada na própria lista.
- O reflog tem busca por mensagem, branch ou hash e filtros por tipo de operação e data.
- Stashes permite aplicar a entrada selecionada ou os itens marcados em lote. Os arquivos são consultados ao selecionar um stash, e o diff é carregado sob demanda.

### Corrigido

- Os editores Monaco preservam a posição de leitura ao redimensionar e ao mudar a quebra de linhas no diff.
- O botão Navegar nesta revisão no Explorador usa a seta de navegação alinhada ao texto.

## 0.2.21 - 2026-12-02

### Adicionado

- Histórico de versões em Configurações → Atualizações, com as mudanças de cada versão e acesso offline.

### Melhorado

- As notas de cada nova versão são publicadas no GitHub e acompanham o pacote de atualização.

## 0.2.20 - 2026-12-02

### Corrigido

- A atualização pública estável passou a usar os links diretos de download do GitHub, sem depender da lista de releases ou da cota da API.

## 0.2.19 - 2026-12-02

### Publicação

- Nova publicação com as funcionalidades da 0.2.18 e registro da checagem do atualizador no procedimento de release.

## 0.2.18 - 2026-12-02

### Adicionado

- Opção de colocar o cabeçalho de projetos em uma linha quando houver espaço.
- Guia e skill de UI/UX do GitStation para Codex e Claude Code.

### Melhorado

- O cherry-pick separa o destino da aplicação imediata do destino configurado na fila e dá mais espaço à mensagem dos commits.
- A fila destaca a resolução de conflitos e reúne os contadores e o progresso numa faixa compacta.

### Corrigido

- Recomeçar um commit em conflito pede confirmação antes de descartar a resolução em andamento.

## 0.2.17 - 2026-12-02

### Corrigido

- A busca no Blame e as cores de sintaxe nos editores Monaco foram corrigidas.

## 0.2.16 - 2026-12-01

### Melhorado

- O Explorador passou a usar a prévia Monaco unificada, com leitura de arquivos mais responsiva e cancelamento de prévias obsoletas.

## 0.2.15 - 2026-12-01

### Adicionado

- Busca no conteúdo e zoom nos editores.
- Reordenação de projetos por arraste na grade principal.

### Melhorado

- A operação antes chamada Sync passou a se chamar Pull com stash.

## 0.2.14 - 2026-12-01

### Adicionado

- O layout das grades e a ordem dos projetos são salvos.

### Melhorado

- A prévia de arquivos do Commit, a apresentação dos destinos do Push e a distinção de conflitos no editor ficaram mais claras.

### Corrigido

- O estado das janelas do diff passou a ser preservado corretamente.

## 0.2.13 - 2026-12-01

### Adicionado

- Busca de texto em todas as abas do histórico e destinos individuais nas regras de checkout, que também podem ser desativadas.

### Melhorado

- As operações mostram o resultado na janela ativa. O grafo e o mapa de branches ficaram mais compactos.

### Corrigido

- Sugestões no checkout e na busca de arquivos.

## 0.2.12 - 2026-11-30

### Adicionado

- Publicação e atualização pelo repositório oficial do GitStation.
- Descoberta de repositórios pela pasta raiz, sem exigir nomes fixos de projeto.

## 0.2.11 - 2026-11-30

### Manutenção

- O teste de seleção da fonte do editor passou a funcionar independentemente das fontes instaladas no Windows.

## 0.2.10 - 2026-11-30

### Melhorado

- Ajustes no menu de contexto e nas colunas da grade de projetos. A ação de abrir o diff no editor externo foi removida das linhas do diff.

### Corrigido

- Fechamento de janelas com animação do Windows, exclusão responsiva de arquivos novos no diff e preservação da fonte selecionada nas configurações.

## 0.2.9 - 2026-11-30

### Melhorado

- Janelas se adaptam à área útil do monitor em que abrem. A busca de comandos foi centralizada e o botão de limpar seleção foi padronizado.

## 0.2.8 - 2026-11-30

### Melhorado

- Cherry-pick e stash mostram o resultado nas próprias janelas. A Saída, as cores dos grupos e a amostra do editor ficaram mais legíveis.
- O guia de SSH passou a explicar como configurar e testar a conexão no GitStation.

## 0.2.7 - 2026-11-29

### Melhorado

- O histórico de arquivos pode ser ampliado sob demanda. A busca, o rastreamento e a retomada de projetos do lote receberam ajustes.
- A transferência de configurações preserva o editor externo e os emblemas locais.

### Corrigido

- O descarte revalida o conteúdo e o diff preserva edições pendentes. Arquivos de configuração danificados são preservados.

## 0.2.6 - 2026-11-29

### Manutenção

- A validação do bundle Monaco ficou consistente no Windows e o teste do Blame deixou de depender do horário da execução.

## 0.2.5 - 2026-11-29

### Melhorado

- Ajustes nos fluxos Git, no histórico e na interface. O CI passou a verificar compilação, testes e o bundle Monaco.

## 0.2.4 - 2026-11-29

### Melhorado

- O roxo do logo ficou consistente no app e no instalador, nos temas claro e escuro.

### Corrigido

- A comparação inclusiva de dois commits passou a incluir as mudanças do commit mais antigo e do mais novo.

## 0.2.3 - 2026-11-28

### Melhorado

- Blame e histórico de arquivos usam Monaco e acompanham a fonte e o tema do editor.
- O histórico só oferece a comparação de dois commits quando há exatamente dois selecionados.
- O azul do logo foi padronizado no app, no ícone e no instalador.

## 0.2.2 - 2026-11-28

### Adicionado

- Busca de arquivos com sugestões no Explorador e personalização da fonte, tamanho e ligaduras no editor.

### Melhorado

- Aparência, atalhos e ícones foram reunidos nas Configurações. Janelas avulsas e botões receberam ajustes de integração com o Windows.

## 0.2.1 - 2026-11-28

### Melhorado

- Ícone do GitStation nas janelas e na barra de tarefas, ações em pílulas e acabamento dos painéis de diff e conflito.
- O tema Monaco passou a realçar métodos, constantes, JSON e colchetes.

## 0.2.0 - 2026-11-28

### Adicionado

- Identidade visual do GitStation com logo hexagonal, famílias de cores, faixa de marca e opção de lateral clara.
- Seleção de tema para o editor de diff e conflitos.

### Melhorado

- Barra de título integrada, ajustes de contraste e cores consistentes nos botões, no grafo e nas configurações.

## 0.1.18 - 2026-11-27

### Corrigido

- A Saída permanece visível ao encolher a janela. A janela maximizada preenche a tela e a barra de status corta textos longos com reticências.

## 0.1.17 - 2026-11-27

### Melhorado

- O Monaco consome menos memória com o diff minimizado. A visualização antiga do diff foi retirada.

### Corrigido

- Refazer no editor de conflito voltou a acompanhar a seleção de trechos.

## 0.1.16 - 2026-11-27

### Adicionado

- Monaco no diff e no editor interno de conflitos. A ferramenta externa de diff e conflito pode ser escolhida nas Configurações.

### Melhorado

- O editor de conflito identifica os lados pelo nome das branches.

## 0.1.15 - 2026-11-27

### Adicionado

- Diff lado a lado ou unificado, quebra de linhas, contexto ajustável, navegação por teclado e edição da cópia de trabalho.
- Aplicação, retirada e descarte por trecho ou linha, além de consulta de autoria, histórico e cópia do patch.

### Corrigido

- A busca inclui linhas removidas e revela os resultados nas visualizações do diff. Operações por linha revalidam a branch e o HEAD.

## 0.1.14 - 2026-11-27

### Adicionado

- Gestão de branches locais e ações para continuar ou abortar operações Git que ficaram pela metade.
- Seleção de todos os arquivos de alterações locais no diff.

## 0.1.13 - 2026-11-27

### Adicionado

- Várias regras de alinhamento de checkout, cada uma com suas origens e seu grupo de destino.

## 0.1.12 - 2026-11-26

### Melhorado

- Realce de sintaxe no Explorador e no diff, paleta sobre o campo de busca e menu de projeto menor, com submenus.
- Atualização e instalação com a apresentação do GitStation.

### Corrigido

- Navegação e rolagem entre mudanças no diff.

## 0.1.11 - 2026-11-26

### Melhorado

- Grade e histórico mais compactos, janelas ajustadas à área útil e botões de diálogo com hierarquia mais clara.
- A regra de checkout virou um interruptor na lateral. Os perfis de uso foram removidos.

## 0.1.10 - 2026-11-26

### Melhorado

- O aplicativo passou a se chamar GitStation.

### Corrigido

- Ajustes nos fluxos de cherry-pick e clone.

## 0.1.9 - 2026-11-26

### Adicionado

- Backup de configurações, com refinamentos nos fluxos do aplicativo.

## 0.1.8 - 2026-11-26

### Melhorado

- Revisão de arquivos e navegação no Explorador, histórico e fila de cherry-pick.
- Ações avançadas para trabalhar com alterações e operações Git.

## 0.1.7 - 2026-11-26

### Manutenção

- Testes de interface passaram a compartilhar o mesmo dispatcher WPF.

## 0.1.6 - 2026-11-26

### Melhorado

- Ampliação dos fluxos Git, da consulta de histórico e da organização de projetos.

## 0.1.5 - 2026-11-26

### Melhorado

- Ajustes no diff, no histórico de commits e na navegação do aplicativo.

## 0.1.4 - 2026-11-26

### Adicionado

- Alinhamento das dependências por tag ao trocar de branch.

### Melhorado

- Reorganização dos controles da interface.

## 0.1.3 - 2026-11-25

### Melhorado

- Ajustes no histórico, no diff, no SSH e no fluxo de atualização.

## 0.1.2 - 2026-11-25

### Adicionado

- Importação de repositórios a partir de uma pasta.

### Melhorado

- Histórico e fluxo de descarte de alterações aprimorados.

## 0.1.1 - 2026-11-25

### Adicionado

- Primeira versão do cliente Git para Windows, com painel de projetos, clone, inicialização de repositórios, merge, revert, histórico e reset.
