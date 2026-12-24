using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace LTail.Views;

/// <summary>
/// Os botões da janela como o GNOME do usuário os desenha nos outros apps: o gtk.css do Dracula-AMOLED
/// faz deles os círculos do macOS, de 14, um a cada 25, com o símbolo do Adwaita só com o ponteiro em
/// cima e os três cinza com a janela atrás de outra. A ordem e o lado vêm do button-layout do GNOME.
/// Cópia do BotoesDoGnome do GRepos (que veio do GTerm): correção feita num vale para os outros.
/// </summary>
public sealed class BotoesDoGnome : StackPanel
{
    public const double Lado = 22;
    public const double Vao = 3;

    // sem gsettings (outra área de trabalho), os três à direita, na ordem do GNOME
    public const string LayoutPadrao = ":minimize,maximize,close";

    /// <summary>O button-layout do GNOME; os testes põem um fixo para não depender da máquina.</summary>
    public static Func<string> LerLayout { get; set; } = LerDoGsettings;

    private static string? _layoutLido;

    private const string Minimizar = "M4 10.0078h8v1.98828h-8z";
    private const string Maximizar = "M3.988281 3.992188v8.011718H12V3.992188zm2 2H10v4.011718H5.988281z";
    private const string Restaurar = "M4.988281 4.992188v6.011718H11V4.992188zm2 2H9v2.011718H6.988281z";
    private const string Fechar = "M4 4h1.03125c.253906.011719.511719.128906.6875.3125L8 6.59375l2.3125-2.28125" +
        "c.265625-.230469.445312-.304688.6875-.3125h1v1c0 .285156-.035156.550781-.25.75L9.46875 8.03125l2.25 2.25" +
        "c.1875.1875.28125.453125.28125.71875v1h-1c-.265625 0-.53125-.09375-.71875-.28125L8 9.4375l-2.28125 2.28125" +
        "C5.53125 11.90625 5.265625 12 5 12H4v-1c0-.265625.09375-.53125.28125-.71875l2.28125-2.25L4.28125 5.75" +
        "C4.070312 5.554688 3.976562 5.28125 4 5z";

    private readonly Window _janela;

    public BotoesDoGnome(Window janela, IEnumerable<string> botoes)
    {
        _janela = janela;
        Orientation = Orientation.Horizontal;
        Spacing = Vao;
        foreach (var tipo in botoes)
        {
            var (cor, acao) = tipo switch
            {
                "close" => ("#ff5f57", (Action)janela.Close),
                "minimize" => ("#febc2e", () => janela.WindowState = WindowState.Minimized),
                _ => ("#28c840", () => janela.WindowState =
                    janela.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
            };
            var botao = new Botao(Brush.Parse(cor));
            botao.Classes.Add(tipo);
            botao.Click += (_, _) => acao();
            Children.Add(botao);
        }
        janela.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.IsActiveProperty || e.Property == Window.WindowStateProperty) Atualizar();
        };
        janela.ActualThemeVariantChanged += (_, _) => Atualizar();
        Atualizar();
    }

    public static double Largura(int quantos) => quantos == 0 ? 0 : quantos * Lado + (quantos - 1) * Vao;

    /// <summary>
    /// Os botões de cada lado no button-layout ("appmenu:minimize,maximize,close"): antes dos dois-pontos
    /// é a esquerda. O que não é botão da janela (appmenu, icon, spacer) fica fora.
    /// </summary>
    public static (List<string> Esquerda, List<string> Direita) Separar(string? layout)
    {
        var partes = (layout ?? "").Trim().Trim('\'', '"').Split(':', 2);
        static List<string> Botoes(string lado) => lado
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(b => b is "minimize" or "maximize" or "close")
            .Distinct()
            .ToList();
        return (Botoes(partes[0]), partes.Length > 1 ? Botoes(partes[1]) : []);
    }

    /// <summary>O layout lido uma vez por execução (o gsettings custa um processo).</summary>
    public static (List<string> Esquerda, List<string> Direita) Layout() => Separar(_layoutLido ??= LerLayout());

    internal static void EsquecerLayout() => _layoutLido = null;

    private static string LerDoGsettings()
    {
        try
        {
            using var gsettings = Process.Start(new ProcessStartInfo("gsettings",
                ["get", "org.gnome.desktop.wm.preferences", "button-layout"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (gsettings is null) return LayoutPadrao;
            var saida = gsettings.StandardOutput.ReadToEndAsync();
            if (!gsettings.WaitForExit(2000))
            {
                gsettings.Kill();
                return LayoutPadrao;
            }
            return gsettings.ExitCode == 0 ? saida.Result.Trim() : LayoutPadrao;
        }
        catch (Exception)
        {
            return LayoutPadrao;
        }
    }

    private void Atualizar()
    {
        foreach (var botao in Children.OfType<Botao>())
        {
            botao.Pintar(_janela.IsActive, _janela.ActualThemeVariant != ThemeVariant.Light);
            botao.Simbolo = botao.Classes.Contains("close") ? Fechar
                : botao.Classes.Contains("minimize") ? Minimizar
                : _janela.WindowState == WindowState.Maximized ? Restaurar : Maximizar;
        }
    }

    /// <summary>Um círculo que não pega o foco: o teclado fica onde estava.</summary>
    private sealed class Botao : Button
    {
        private static readonly IBrush Cinza = Brush.Parse("#3a3a3a");
        private static readonly IBrush CinzaClaro = Brush.Parse("#c8ccd2");
        private readonly IBrush _cor;
        private readonly Ellipse _circulo = new()
        {
            Width = 14,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        private readonly Avalonia.Controls.Shapes.Path _simbolo = new() { Fill = Brush.Parse("#99000000"), IsVisible = false };

        public Botao(IBrush cor)
        {
            _cor = cor;
            _circulo.Fill = cor;
            Width = Lado;
            Height = Lado;
            Focusable = false;
            Cursor = new Cursor(StandardCursorType.Arrow);
            Template = new FuncControlTemplate<Botao>((botao, _) => new Panel
            {
                Background = Brushes.Transparent,
                Children =
                {
                    botao._circulo,
                    new Viewbox
                    {
                        Width = 10,
                        Height = 10,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new Canvas { Width = 16, Height = 16, Children = { botao._simbolo } },
                    },
                },
            });
        }

        public void Pintar(bool ativa, bool escuro) => _circulo.Fill = ativa ? _cor : escuro ? Cinza : CinzaClaro;

        public string Simbolo
        {
            set => _simbolo.Data = Geometry.Parse(value);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsPointerOverProperty) _simbolo.IsVisible = IsPointerOver;
        }
    }
}
