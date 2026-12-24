using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;

namespace LTail.Views;

/// <summary>
/// A moldura das janelas no Linux, como a do GTerm: sem a barra do sistema, com uma barra
/// desenhada pelo app no lugar. No GNOME, a barra que o Mutter põe nas janelas X11 não segue o
/// tema do app (nem os botões do gtk.css do usuário) e ficava uma faixa à parte por cima da tela.
/// Aqui a janela fica sem moldura do sistema e o template faz o que ela fazia: a barra com o
/// título e os botões do GNOME (BotoesDoGnome, no lado e na ordem do button-layout), arrastar
/// pela barra (o Mutter cuida do encaixe nas bordas da tela), redimensionar pelas beiradas, o fio
/// em volta no lugar da sombra e os cantos de 15 do libadwaita.
///
/// No GTerm a faixa das abas é a barra e só a janela principal muda; aqui é um template de Window
/// aplicado por estilo, que pega também os diálogos, e antes de a janela aparecer. A janela com a
/// classe <see cref="SemBarra"/> (a paleta) fica só com o fio e os cantos.
/// </summary>
public static class JanelaDoLinux
{
    /// <summary>Classe da janela que não tem barra: a paleta, que é um atalho e não uma tela.</summary>
    public const string SemBarra = "semBarra";

    // os 22 dos botões com 6 de folga em cima e embaixo; a barra do Windows tem 31
    public const double AlturaDaBarra = 34;

    // a beirada que redimensiona: fina, por cima do conteúdo
    private const double Beirada = 5;

    // do botão da ponta até a beirada da janela, como no GTerm
    private const double MargemDosBotoes = 5;

    /// <summary>O estilo que o App liga fora do Windows; os testes ligam numa janela só.</summary>
    public static Style Estilo() => new(x => x.Is<Window>())
    {
        Setters =
        {
            new Setter(Window.SystemDecorationsProperty, SystemDecorations.None),
            new Setter(TopLevel.TransparencyLevelHintProperty, new[] { WindowTransparencyLevel.Transparent }),
            new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<Window>(Montar)),
        },
    };

    /// <summary>
    /// Os botões que a janela mostra, dos que o button-layout pede, como os apps GTK: minimizar só
    /// na janela da barra de tarefas (diálogo modal não se minimiza sozinho) e maximizar só na que
    /// redimensiona. Fechar, sempre.
    /// </summary>
    public static List<string> Filtrar(IEnumerable<string> botoes, bool redimensiona, bool naBarraDeTarefas) =>
        botoes.Where(b => b switch
        {
            "minimize" => naBarraDeTarefas,
            "maximize" => redimensiona,
            _ => true,
        }).ToList();

    /// <summary>
    /// O raio dos cantos da janela: os 15 dos apps libadwaita, e canto reto maximizada ou em tela
    /// cheia, como eles. Sem transparência (X11 sem compositor) também reto: o canto cortado sairia
    /// preto. O mesmo do MainWindow.Linux.cs do GTerm.
    /// </summary>
    internal static double RaioDosCantos(WindowState estado, bool transparente) =>
        transparente && estado is not (WindowState.Maximized or WindowState.FullScreen) ? 15 : 0;

    // as janelas que já somaram a barra ao mínimo: o template pode ser montado de novo
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> MinimoComBarra = new();

    /// <summary>
    /// A barra do sistema, no Windows, fica fora da área da janela; esta fica dentro. O mínimo de
    /// cada tela foi medido lá, para o conteúdo: sem somar a barra, aqui sobravam 35 a menos e, no
    /// tamanho mínimo, os campos encavalavam (foi a edição de Releases). Só o mínimo: o tamanho de
    /// abertura pode ser o guardado, que já é medido com a barra.
    /// </summary>
    internal static void SomarBarraAoMinimo(Window janela)
    {
        if (janela.MinHeight > 0 && MinimoComBarra.TryAdd(janela, new object()))
            janela.MinHeight += AlturaDaBarra + 1;
    }

    private static Control Montar(Window janela, INameScope escopo)
    {
        var semBarra = janela.Classes.Contains(SemBarra);
        if (!semBarra) SomarBarraAoMinimo(janela);

        // o que o template do Fluent faz com o conteúdo
        var conteudo = new ContentPresenter
        {
            Name = "PART_ContentPresenter",
            [!ContentPresenter.ContentProperty] = janela[!ContentControl.ContentProperty],
            [!ContentPresenter.ContentTemplateProperty] = janela[!ContentControl.ContentTemplateProperty],
            [!ContentPresenter.HorizontalContentAlignmentProperty] = janela[!ContentControl.HorizontalContentAlignmentProperty],
            [!ContentPresenter.VerticalContentAlignmentProperty] = janela[!ContentControl.VerticalContentAlignmentProperty],
            [!Layoutable.MarginProperty] = janela[!TemplatedControl.PaddingProperty],
        };
        conteudo.RegisterInNameScope(escopo);

        var corpo = new Grid { RowDefinitions = new RowDefinitions(semBarra ? "*" : "Auto,*") };
        if (!semBarra) corpo.Children.Add(Barra(janela));
        Grid.SetRow(conteudo, semBarra ? 0 : 1);
        corpo.Children.Add(conteudo);

        // os cantos redondos: a janela transparente e o conteúdo numa moldura que corta o que
        // passa deles. O fundo da janela vai para a moldura
        var moldura = new Border
        {
            ClipToBounds = true,
            [!Border.BackgroundProperty] = janela[!TemplatedControl.BackgroundProperty],
            Child = new VisualLayerManager { Child = corpo },
        };

        // sem a sombra do sistema, um fio em volta separa a janela das outras
        var contorno = new Border { Name = "ContornoDaJanela", BorderThickness = new Thickness(1), IsHitTestVisible = false };
        contorno.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Border"));

        var beiradas = Beiradas(janela);

        void Ajustar()
        {
            var normal = janela.WindowState == WindowState.Normal;
            beiradas.IsVisible = normal && janela.CanResize;
            contorno.IsVisible = normal;
            var raio = new CornerRadius(RaioDosCantos(janela.WindowState,
                janela.ActualTransparencyLevel == WindowTransparencyLevel.Transparent));
            moldura.CornerRadius = contorno.CornerRadius = raio;
        }
        janela.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == TopLevel.ActualTransparencyLevelProperty
                || e.Property == Window.CanResizeProperty)
                Ajustar();
        };
        Ajustar();

        return new Panel { Children = { moldura, contorno, beiradas } };
    }

    /// <summary>A barra: título no meio, botões do GNOME nos lados, e arrasta a janela.</summary>
    private static Control Barra(Window janela)
    {
        var (esquerda, direita) = BotoesDoGnome.Separar(BotoesDoGnome.LerLayout());
        esquerda = Filtrar(esquerda, janela.CanResize, janela.ShowInTaskbar);
        direita = Filtrar(direita, janela.CanResize, janela.ShowInTaskbar);

        var grade = new Grid { Height = AlturaDaBarra };

        // no meio da janela, não do espaço que sobra: a folga é a mesma dos dois lados
        var folga = MargemDosBotoes + Math.Max(BotoesDoGnome.Largura(esquerda.Count), BotoesDoGnome.Largura(direita.Count)) + 10;
        var titulo = new TextBlock
        {
            Name = "TituloDaJanela",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(folga, 0),
            IsHitTestVisible = false,
            [!TextBlock.TextProperty] = janela[!Window.TitleProperty],
        };
        titulo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextDim"));
        grade.Children.Add(titulo);

        if (esquerda.Count > 0)
            grade.Children.Add(new BotoesDoGnome(janela, esquerda)
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(MargemDosBotoes, 0, 0, 0),
            });
        if (direita.Count > 0)
            grade.Children.Add(new BotoesDoGnome(janela, direita)
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, MargemDosBotoes, 0),
            });

        var barra = new Border { Name = "BarraDaJanela", BorderThickness = new Thickness(0, 0, 0, 1), Child = grade };
        barra.Bind(Border.BackgroundProperty, new DynamicResourceExtension("BgPanel"));
        barra.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Border"));

        // o clique nos botões não chega aqui: o Button marca o evento como tratado
        barra.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(barra).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2)
            {
                if (janela.CanResize)
                    janela.WindowState = janela.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }
            else
                janela.BeginMoveDrag(e);
            e.Handled = true;
        };

        // atrás de outra janela o título apaga, como os botões
        void Ativa() => titulo.Opacity = janela.IsActive ? 1 : 0.6;
        janela.PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowBase.IsActiveProperty) Ativa();
        };
        Ativa();

        return barra;
    }

    /// <summary>As beiradas que redimensionam, por cima de tudo. Maximizada, não há o que redimensionar.</summary>
    private static Panel Beiradas(Window janela)
    {
        var beiradas = new Panel { Name = "BeiradasDaJanela" };
        foreach (var (borda, h, v, largura, altura, cursor) in new (WindowEdge, HorizontalAlignment, VerticalAlignment, double, double, StandardCursorType)[]
                 {
                     (WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch, Beirada, double.NaN, StandardCursorType.LeftSide),
                     (WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch, Beirada, double.NaN, StandardCursorType.RightSide),
                     (WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, Beirada, StandardCursorType.TopSide),
                     (WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, Beirada, StandardCursorType.BottomSide),
                     (WindowEdge.NorthWest, HorizontalAlignment.Left, VerticalAlignment.Top, Beirada * 2, Beirada * 2, StandardCursorType.TopLeftCorner),
                     (WindowEdge.NorthEast, HorizontalAlignment.Right, VerticalAlignment.Top, Beirada * 2, Beirada * 2, StandardCursorType.TopRightCorner),
                     (WindowEdge.SouthWest, HorizontalAlignment.Left, VerticalAlignment.Bottom, Beirada * 2, Beirada * 2, StandardCursorType.BottomLeftCorner),
                     (WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom, Beirada * 2, Beirada * 2, StandardCursorType.BottomRightCorner),
                 })
        {
            var area = new Border
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = h,
                VerticalAlignment = v,
                Width = largura,
                Height = altura,
                Cursor = new Cursor(cursor),
            };
            area.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(area).Properties.IsLeftButtonPressed) return;
                janela.BeginResizeDrag(borda, e);
                e.Handled = true;
            };
            beiradas.Children.Add(area);
        }
        return beiradas;
    }
}
