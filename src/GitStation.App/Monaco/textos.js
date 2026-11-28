// Textos do editor em português. O pacote pt-br do monaco-editor 0.58 vem vazio, então traduzimos os textos que aparecem
// no diff, no conflito e na busca. Os números são os índices do NLS do monaco-editor 0.58.0: ao atualizar a versão, confira
// com `localize(N, '...')` em node_modules/monaco-editor/esm/vs. Precisa ser importado antes do editor.
const textos = {
    112: 'Ir para a próxima diferença',
    113: 'Ir para a diferença anterior',
    119: 'nenhuma linha mudou',
    120: '1 linha mudou',
    121: '{0} linhas mudaram',
    129: 'Copiar linhas removidas',
    130: 'Copiar linha removida',
    131: 'Copiar linhas alteradas',
    132: 'Copiar linha alterada',
    140: 'Recolher trecho igual',
    141: '{0} linhas iguais',
    142: 'Clique ou arraste para mostrar mais acima',
    143: 'Mostrar trecho igual',
    144: 'Clique ou arraste para mostrar mais abaixo',
    145: 'Recolher linhas iguais',
    146: 'Mostrar {0} linhas iguais',
    147: '{0} linhas iguais',
    148: 'Clique duas vezes para abrir',
    149: 'Recolher linhas iguais',
    151: 'Código movido, com mudanças, para as linhas {0}-{1}',
    152: 'Código movido, com mudanças, das linhas {0}-{1}',
    153: 'Código movido para as linhas {0}-{1}',
    154: 'Código movido das linhas {0}-{1}',
    844: 'Ir para a linha/coluna...',
    873: 'Recortar',
    877: 'Copiar',
    881: 'Colar',
    1004: 'Nada encontrado.',
    1009: 'Buscar',
    1017: 'Substituir',
    1026: 'Buscar',
    1027: 'Buscar',
    1028: 'Anterior',
    1029: 'Próximo',
    1030: 'Buscar na seleção',
    1031: 'Fechar',
    1032: 'Substituir',
    1033: 'Substituir',
    1034: 'Substituir',
    1035: 'Substituir tudo',
    1036: 'Mostrar substituir',
    1038: '{0} de {1}',
    1039: 'Nenhum resultado',
    1040: '{0} encontrados',
};

const mensagens = [];
for (const [indice, texto] of Object.entries(textos)) mensagens[Number(indice)] = texto;
globalThis._VSCODE_NLS_MESSAGES = mensagens;
globalThis._VSCODE_NLS_LANGUAGE = 'pt-br';
