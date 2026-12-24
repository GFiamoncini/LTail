using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using LTail.Tailscale;
using LTail.Views;

namespace LTail;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Styles.Add(JanelaDoLinux.Estilo());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Servicos.Atualizador.LimparAntigo();
            var config = Config.Ler();
            AplicarTema(config.Tema);
            var janela = new MainWindow(new Servico(Environment.GetEnvironmentVariable("LTAIL_SOCKET")), config);
            desktop.MainWindow = janela;
            Instancia.Servir(janela.TrazerParaFrente);
            desktop.Exit += (_, _) => Instancia.Parar();
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void AplicarTema(string tema)
    {
        if (Current is { } app)
            app.RequestedThemeVariant = tema switch { "claro" => ThemeVariant.Light, "sistema" => ThemeVariant.Default, _ => ThemeVariant.Dark };
    }
}
