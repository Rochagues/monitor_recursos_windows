using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using PainelPC.App.Modelos;

namespace PainelPC.App;

/// <summary>
/// Usado na integração contínua: passa por todas as telas com dados reais da máquina e falha se
/// a lista de processos ficar vazia ou se houver erro de ligação na interface.
/// </summary>
internal sealed class TesteDeAbertura : TraceListener
{
    private readonly List<string> _erros = [];
    private string _linha = "";

    public TesteDeAbertura()
    {
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(this);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
    }

    public override void Write(string? message) => _linha += message;

    public override void WriteLine(string? message)
    {
        _erros.Add(_linha + message);
        _linha = "";
    }

    public async Task<int> ExecutarAsync(
        Window janela, JanelaPrincipalViewModel modelo, ILogger log, string? pastaDasCapturas)
    {
        await Task.Delay(TimeSpan.FromSeconds(8)); // algumas amostras
        var indice = 0;
        var falhou = false;
        foreach (var pagina in modelo.Paginas)
        {
            modelo.Selecionada = pagina;
            await Task.Delay(TimeSpan.FromSeconds(pagina is InicializacaoViewModel ? 8 : 3));

            if (pagina is ProcessosViewModel processos)
            {
                processos.Selecionada = processos.Linhas.FirstOrDefault();
                await Task.Delay(TimeSpan.FromSeconds(1));
                log.LogInformation("Linhas de processos: {Quantidade}", processos.Linhas.Count);
                falhou |= processos.Linhas.Count == 0;
            }

            if (pagina is HistoricoViewModel historico)
            {
                log.LogInformation("Aplicativos no histórico: {Quantidade}", historico.Aplicativos.Count);
            }

            janela.UpdateLayout();
            log.LogInformation("Tela aberta: {Tela}", pagina.Titulo);
            if (pastaDasCapturas is not null && indice < 4)
            {
                Capturar(janela, Path.Combine(pastaDasCapturas, $"tela{indice}.png"));
            }

            indice++;
        }

        foreach (var erro in _erros)
        {
            log.LogError("Erro de ligação: {Erro}", erro);
        }

        return falhou || _erros.Count > 0 ? 1 : 0;
    }

    private static void Capturar(Window janela, string arquivo)
    {
        var conteudo = (FrameworkElement)janela.Content;
        var tamanho = new Rect(0, 0, conteudo.ActualWidth, conteudo.ActualHeight);
        var visual = new DrawingVisual();
        using (var desenho = visual.RenderOpen())
        {
            desenho.DrawRectangle(Brushes.White, null, tamanho); // o fundo do tema é transparente aqui
            desenho.DrawRectangle(new VisualBrush(conteudo), null, tamanho);
        }

        var imagem = new RenderTargetBitmap((int)tamanho.Width, (int)tamanho.Height, 96, 96, PixelFormats.Pbgra32);
        imagem.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        using var saida = File.Create(arquivo);
        png.Save(saida);
    }
}
