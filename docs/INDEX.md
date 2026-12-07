# Documentação do GitStation

Comece por aqui. As regras gerais para agentes estão em `AGENTS.md`, na raiz.

| Documento | Quando ler |
|---|---|
| [MAPA.md](MAPA.md) | Para achar onde fica uma funcionalidade (tela, operação, leitura do Git). |
| [ARQUITETURA.md](ARQUITETURA.md) | Para entender os contratos (`Resultado`, `GitArgs`, `OperacaoEmLote`, catálogo de comandos) e como criar uma operação ou um módulo. |
| [RESTRICOES.md](RESTRICOES.md) | Antes de mexer em Git, empacotamento, testes WPF ou arquivos: armadilhas que já custaram tempo. |
| [TRADUCAO.md](TRADUCAO.md) | Para escrever ou mudar texto da interface, mexer em plural, data ou idioma, ou incluir um idioma. |
| [UI-UX.md](UI-UX.md) | Para criar, ajustar ou auditar telas WPF e usar as galerias de captura. |
| [CHANGELOG.md](../CHANGELOG.md) e [CHANGELOG.en.md](../CHANGELOG.en.md) | Para consultar ou registrar as mudanças de cada versão (cada release registra as duas línguas). |
| [README.md](../README.md) | Como o usuário usa cada tela. Atualize quando o comportamento visível mudar, também no [README.en.md](../README.en.md). As capturas ficam em `docs/imagens` (português) e `docs/imagens/en` (inglês), com os mesmos nomes. |

Como esta pasta cresce: um documento por assunto, não por funcionalidade entregue. Descreva o sistema como ele é hoje, sem histórico de tarefas. Uma descoberta que não vira linha aqui custa o mesmo tempo na próxima vez.
