using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using PainelPC.App.Modelos;

namespace PainelPC.App;

/// <summary>Gráfico de linha simples. Trechos sem medição ficam em branco.</summary>
public sealed class Grafico : FrameworkElement
{
    public static readonly DependencyProperty PontosProperty = Registrar<IReadOnlyList<PontoDoGrafico>?>(nameof(Pontos), null);
    public static readonly DependencyProperty TituloProperty = Registrar(nameof(Titulo), "");
    public static readonly DependencyProperty UnidadeProperty = Registrar(nameof(Unidade), "");

    public IReadOnlyList<PontoDoGrafico>? Pontos
    {
        get => (IReadOnlyList<PontoDoGrafico>?)GetValue(PontosProperty);
        set => SetValue(PontosProperty, value);
    }

    public string Titulo
    {
        get => (string)GetValue(TituloProperty);
        set => SetValue(TituloProperty, value);
    }

    public string Unidade
    {
        get => (string)GetValue(UnidadeProperty);
        set => SetValue(UnidadeProperty, value);
    }

    protected override void OnRender(DrawingContext desenho)
    {
        var cor = TextElement.GetForeground(this);
        var area = new Rect(0, 20, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight - 38));
        if (area.Width < 20 || area.Height < 20)
        {
            return;
        }

        var pontos = Pontos ?? [];
        var medidos = pontos.Where(p => p.Valor is not null).ToList();
        var maximo = Math.Max(1, medidos.Count == 0 ? 1 : medidos.Max(p => p.Valor!.Value) * 1.1);
        if (Unidade == "%")
        {
            maximo = Math.Min(100, Math.Max(10, maximo));
        }

        Escrever(desenho, cor, medidos.Count == 0
            ? $"{Titulo}: sem medições"
            : $"{Titulo} (escala até {maximo.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} {Unidade})", new Point(0, 0));
        desenho.DrawRectangle(null, new Pen(cor, 0.4), area);
        if (medidos.Count == 0)
        {
            return;
        }

        var inicio = pontos[0].Instante;
        var duracao = Math.Max(1, (pontos[^1].Instante - inicio).TotalSeconds);
        var caneta = new Pen(cor, 1.5);
        Point? anterior = null;
        var passoNormal = duracao / Math.Max(1, pontos.Count - 1);
        DateTimeOffset? instanteAnterior = null;
        foreach (var ponto in pontos)
        {
            if (ponto.Valor is not { } valor)
            {
                anterior = null;
                continue;
            }

            var atual = new Point(
                area.Left + area.Width * (ponto.Instante - inicio).TotalSeconds / duracao,
                area.Bottom - area.Height * Math.Min(1, valor / maximo));

            // Não liga pontos separados por um período sem coleta.
            if (anterior is { } a && (ponto.Instante - instanteAnterior!.Value).TotalSeconds <= passoNormal * 3)
            {
                desenho.DrawLine(caneta, a, atual);
            }
            else
            {
                desenho.DrawEllipse(cor, null, atual, 1, 1);
            }

            anterior = atual;
            instanteAnterior = ponto.Instante;
        }

        const string Formato = "dd/MM HH:mm";
        Escrever(desenho, cor, inicio.ToLocalTime().ToString(Formato, CultureInfo.InvariantCulture), new Point(0, area.Bottom + 2));
        var fim = pontos[^1].Instante.ToLocalTime().ToString(Formato, CultureInfo.InvariantCulture);
        Escrever(desenho, cor, fim, new Point(Math.Max(0, area.Right - 70), area.Bottom + 2));
    }

    private void Escrever(DrawingContext desenho, Brush cor, string texto, Point onde) =>
        desenho.DrawText(
            new FormattedText(
                texto, CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, cor, VisualTreeHelper.GetDpi(this).PixelsPerDip),
            onde);

    private static DependencyProperty Registrar<T>(string nome, T padrao) => DependencyProperty.Register(
        nome, typeof(T), typeof(Grafico),
        new FrameworkPropertyMetadata(padrao, FrameworkPropertyMetadataOptions.AffectsRender));
}
