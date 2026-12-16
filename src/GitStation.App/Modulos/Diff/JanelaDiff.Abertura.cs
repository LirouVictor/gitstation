using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using GitStation.App.Controles;
using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;
using GitStation.Core.Saida;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Diff;

public partial class JanelaDiff
{
    public sealed partial class Fabrica
    {
        /// <summary>
        /// Abre o diff na ferramenta escolhida em Configurações > Git. Sem revisões e com arquivo, é a prévia só leitura de um
        /// arquivo local. O interno também é o caminho quando a ferramenta externa não tem o que comparar.
        /// </summary>
        public async Task AbrirAsync(AlvoDoDiff alvo, Window dona, bool modal = false, EscopoDoDiff escopoInicial = EscopoDoDiff.Todas,
            string? textoParaRealcar = null)
        {
            var abertura = escopoInicial == EscopoDoDiff.Todas
                ? await DecidirAsync(alvo)
                : Core.Resultado.Ok<AberturaDoDiff>(new AberturaDoDiff.Interno());
            if (!abertura.EhOk)
            {
                await new DialogosDiff(dona).MostrarErroAsync(abertura.Erro);
                return;
            }
            switch (abertura.Valor)
            {
                case AberturaDoDiff.Programa programa:
                    Iniciar(programa, dona);
                    break;
                case AberturaDoDiff.DiffToolDoGit difftool:
                    RodarDiffTool(difftool, alvo);
                    break;
                default:
                    MostrarInterno(alvo, dona, modal, escopoInicial, textoParaRealcar);
                    break;
            }
        }

        async Task<Core.Resultado<AberturaDoDiff>> DecidirAsync(AlvoDoDiff alvo)
        {
            if (configuracoes is null || roteador is null) return Core.Resultado.Ok<AberturaDoDiff>(new AberturaDoDiff.Interno());
            var atual = configuracoes.Atual;
            var ferramenta = FerramentasDeDiff.Normalizar(atual.Git.FerramentaDeDiff);
            var tortoise = ferramenta == FerramentasDeDiff.Tortoise ? FerramentasExternasDeDiff.TortoiseProc(atual.Caminhos.TortoiseGit) : null;
            var winMerge = ferramenta == FerramentasDeDiff.WinMerge ? FerramentasExternasDeDiff.WinMergeExe(atual.Caminhos.WinMerge) : null;
            return await roteador.DecidirAsync(alvo, ferramenta, tortoise, winMerge, caminhos: atual.Caminhos);
        }

        void MostrarInterno(AlvoDoDiff alvo, Window dona, bool modal, EscopoDoDiff escopoInicial, string? textoParaRealcar)
        {
            var janela = (alvo.Revisoes, alvo.Arquivo) switch
            {
                (null, null) => Criar(alvo.Repo),
                (null, { } arquivo) => CriarPrevia(alvo.Repo, arquivo, escopoInicial),
                ({ } revisoes, null) => CriarRevisoes(alvo.Repo, revisoes),
                ({ } revisoes, { } arquivo) => CriarDiffDeArquivo(alvo.Repo, revisoes, arquivo),
            };
            janela._buscaNoDiff = (alvo.Arquivo, textoParaRealcar);
            if (!string.IsNullOrEmpty(textoParaRealcar)) janela.Monaco.PrepararRealceDaBusca();
            ServicoDeJanelas.CentralizarNaDona(janela, dona, modal);
            if (modal) janela.ShowDialog();
            else janela.Show();
        }

        static void Iniciar(AberturaDoDiff.Programa programa, Window dona)
        {
            try
            {
                Process.Start(new ProcessStartInfo(programa.Exe, programa.Argumentos) { UseShellExecute = false })?.Dispose();
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                new DialogosDiff(dona).InformarAsync(Textos.Ler("DiffNaoAbriuFerramenta"), ex.Message).SemEsperar();
            }
        }

        // O git difftool só termina quando o WinMerge fecha: roda sem segurar a tela.
        void RodarDiffTool(AberturaDoDiff.DiffToolDoGit difftool, AlvoDoDiff alvo)
        {
            if (git is null) return;
            var nome = System.IO.Path.GetFileName(alvo.Repo.TrimEnd('\\', '/'));
            var personalizada = configuracoes?.Atual.Git.FerramentaDeDiff == FerramentasDeDiff.Personalizada;
            saida?.Escrever(Textos.Formatar(personalizada ? "DiffExternoAbrindo" : "ProjAbrindoWinMerge", nome), TipoDeLinha.Fraco);
            Task.Run(async () =>
            {
                var resultado = await git.ExecutarBrutoAsync(difftool.Comando);
                if (!resultado.Sucesso) saida?.Escrever(Textos.Formatar(personalizada ? "DiffExternoFalhou" : "ProjWinMergeNaoAbriu", nome, resultado.TextoErro.Trim()), TipoDeLinha.Erro);
            }).SemEsperar();
        }
    }
}
