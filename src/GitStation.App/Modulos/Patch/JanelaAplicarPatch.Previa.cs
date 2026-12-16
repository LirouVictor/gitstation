using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Patch;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Patch;

public partial class JanelaAplicarPatch
{
    /// <summary>Lê de novo o patch no destino escolhido: arquivos, +/− e se encaixa. Termina quando a prévia aparece.</summary>
    internal Task AnalisarAsync() => _analise.LerAsync(async cancelar =>
    {
        if (_projeto is not { } projeto || _patch is not { } patch) return;
        _previa = null;
        Aplicar.IsEnabled = false;
        MostrarSituacao(Textos.Ler("PatchConferindo"), TomDeCor.Neutro);
        var selecionado = (Arquivos.SelectedItem as LinhaDoArquivoDoPatch)?.Arquivo.Caminho;
        var resultado = await _leitor.AnalisarAsync(projeto.Caminho, patch, Destino, ComoCommit.IsChecked == true, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!resultado.EhOk)
        {
            MostrarLista([]);
            MostrarSituacao(resultado.Erro.Causa, TomDeCor.Vermelho, resultado.Erro.Explicacao);
            return;
        }
        _previa = resultado.Valor;
        var linhas = _previa.Arquivos.Select(a => new LinhaDoArquivoDoPatch(a)).ToList();
        MostrarLista(linhas);
        Arquivos.SelectedItem = linhas.Find(l => l.Arquivo.Caminho == selecionado) ?? linhas.FirstOrDefault();
        MostrarSituacaoDaPrevia(_previa);
        Aplicar.IsEnabled = _previa.PodeAplicar;
    });

    void MostrarLista(List<LinhaDoArquivoDoPatch> linhas)
    {
        Arquivos.ItemsSource = linhas;
        SemPatch.Visibility = _patch is null ? Visibility.Visible : Visibility.Collapsed;
        var (mais, menos) = (linhas.Sum(l => l.Arquivo.Adicoes ?? 0), linhas.Sum(l => l.Arquivo.Remocoes ?? 0));
        Contagem.Text = linhas.Count == 0 ? "" : $"{Core.Plural.De(linhas.Count, "Arquivos")} · +{mais} −{menos}";
        if (linhas.Count == 0) LimparDiff(Textos.Ler(_patch is null ? "PatchSelecioneArquivo" : "PatchSemArquivos"));
    }

    void MostrarSemPatch()
    {
        Origem.Text = Textos.Ler("PatchNenhumPatch");
        MostrarLista([]);
        MostrarSituacao(Textos.Ler("PatchColeOuAbra"), TomDeCor.Neutro);
    }

    void MostrarSituacaoDaPrevia(PreviaDoPatch previa)
    {
        var locais = previa.Arquivos.Where(a => a.AlteradoLocalmente).Select(a => a.Caminho).ToList();
        var aviso = locais.Count == 0 ? null : Textos.Formatar("PatchAvisoAlteracoesLocais", string.Join(", ", locais.Take(4)) + (locais.Count > 4 ? "…" : ""));
        if (previa.Impedimento is { } impedimento)
        {
            MostrarSituacao(impedimento, TomDeCor.Vermelho, aviso);
            return;
        }
        var conflitos = previa.Arquivos.Count(a => a.Encaixe == EncaixeDoArquivo.Conflito);
        var (texto, tom) = previa.Modo switch
        {
            ModoDoPatch.Direto => (Textos.Ler(previa.ComoCommit ? "PatchEncaixaCommits" : "PatchEncaixa"), TomDeCor.Verde),
            ModoDoPatch.TresVias when conflitos > 0 => (Textos.Formatar("PatchEncaixaComConflito", Core.Plural.De(conflitos, "Arquivos")), TomDeCor.Amarelo),
            ModoDoPatch.TresVias => (Textos.Ler("PatchEncaixaEmTresVias"), TomDeCor.Amarelo),
            _ => (Textos.Formatar(previa.Destino == DestinoDoPatch.SoStaging && !previa.ComoCommit ? "PatchNaoEncaixaStaging" : "PatchNaoEncaixa",
                Core.Plural.De(previa.Arquivos.Count(a => a.Encaixe == EncaixeDoArquivo.NaoEncaixa), "Arquivos")), TomDeCor.Vermelho),
        };
        var detalhe = string.Join(Environment.NewLine, new[] { aviso, previa.Detalhe }.Where(d => !string.IsNullOrWhiteSpace(d)));
        MostrarSituacao(texto, aviso is not null && tom == TomDeCor.Verde ? TomDeCor.Amarelo : tom, detalhe);
    }

    void MostrarSituacao(string texto, TomDeCor tom, string? detalhe = null)
    {
        Situacao.Text = texto;
        Detalhe.Text = detalhe ?? "";
        Detalhe.Visibility = string.IsNullOrWhiteSpace(detalhe) ? Visibility.Collapsed : Visibility.Visible;
        Detalhe.ToolTip = string.IsNullOrWhiteSpace(detalhe) ? null : detalhe;
        IconeDaSituacao.Symbol = tom switch
        {
            TomDeCor.Verde => SymbolRegular.CheckmarkCircle16,
            TomDeCor.Amarelo => SymbolRegular.Warning16,
            TomDeCor.Vermelho => SymbolRegular.ErrorCircle16,
            _ => SymbolRegular.Info16,
        };
        IconeDaSituacao.SetResourceReference(ForegroundProperty, tom switch
        {
            TomDeCor.Verde => "Tema.Verde",
            TomDeCor.Amarelo => "Tema.Amarelo",
            TomDeCor.Vermelho => "Tema.Vermelho",
            _ => "Tema.TextoFraco",
        });
    }

    void AoSelecionarArquivo(object sender, SelectionChangedEventArgs e)
    {
        if (Arquivos.SelectedItem is not LinhaDoArquivoDoPatch linha || _projeto is not { } projeto || _patch is not { } patch)
        {
            _leituraDoDiff.Cancelar();
            return;
        }
        var destino = _previa?.ComoCommit == true ? DestinoDoPatch.PastaEStaging : Destino;
        _leituraDoDiff.LerAsync(cancelar => MostrarDiffAsync(projeto.Caminho, patch, linha.Arquivo, destino, cancelar)).SemEsperar();
    }

    /// <summary>Termina quando o diff aparece (ou o aviso que o substitui).</summary>
    internal async Task MostrarDiffAsync(string repo, byte[] patch, ArquivoDoPatch arquivo, DestinoDoPatch destino, CancellationToken cancelar)
    {
        var conteudo = await _leitor.ConteudoAsync(repo, patch, arquivo, destino, cancelar);
        if (cancelar.IsCancellationRequested || !IsLoaded) return;
        if (!conteudo.EhOk)
        {
            LimparDiff(conteudo.Erro.Causa);
            return;
        }
        var modelo = await _servicoDiff.CompararConteudoAsync(conteudo.Valor.Antes, conteudo.Valor.Depois, cancelar);
        if (cancelar.IsCancellationRequested || !IsLoaded) return;
        if (!modelo.EhOk || modelo.Valor.Motivo != SemTexto.Nao)
        {
            LimparDiff(modelo.EhOk ? Textos.Ler(arquivo.Binario ? "PatchSemDiffBinario" : "HistoricoArquivoSemDiffDeTexto") : modelo.Erro.Causa);
            return;
        }
        Monaco.Visibility = Visibility.Visible;
        AvisoDoDiff.Visibility = Visibility.Collapsed;
        var iniciou = await Monaco.IniciarAsync();
        if (cancelar.IsCancellationRequested) return;
        if (!iniciou)
        {
            LimparDiff(JanelaDiff.SemMonaco);
            return;
        }
        NotaDoDiff.Text = conteudo.Valor.SoTrechos ? Textos.Ler("PatchSoTrechos") : "";
        NotaDoDiff.Visibility = conteudo.Valor.SoTrechos ? Visibility.Visible : Visibility.Collapsed;
        var antes = conteudo.Valor.SoTrechos ? Textos.Ler("PatchLadoTrechoAntes")
            : Textos.Ler(destino == DestinoDoPatch.SoStaging ? "PatchLadoNoStaging" : "PatchLadoAtual");
        var tipo = arquivo.Novo ? TipoAlteracao.Novo : arquivo.Excluido ? TipoAlteracao.Excluido : arquivo.Antigo is null ? TipoAlteracao.Modificado : TipoAlteracao.Renomeado;
        Monaco.Mostrar(new ArquivoAlterado(arquivo.Caminho, tipo, arquivo.Antigo), modelo.Valor, rotulos: (antes, Textos.Ler(conteudo.Valor.SoTrechos ? "PatchLadoTrechoDepois" : "PatchLadoComPatch")));
    }

    void LimparDiff(string aviso)
    {
        _leituraDoDiff.Cancelar();
        Monaco.Limpar();
        Monaco.Visibility = Visibility.Collapsed;
        NotaDoDiff.Visibility = Visibility.Collapsed;
        AvisoDoDiff.Text = aviso;
        AvisoDoDiff.Visibility = Visibility.Visible;
    }
}
