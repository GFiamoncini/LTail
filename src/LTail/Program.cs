using Avalonia;

namespace LTail;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // guardado já: depois de uma atualização o /proc/self/exe aponta para o ".old"
        Servicos.Atualizador.Executavel = Environment.ProcessPath;
        if (args.Contains("--version"))
        {
            Console.WriteLine(ViewModels.JanelaViewModel.VersaoDoLTail);
            return 0;
        }
        if (args.Contains("-h") || args.Contains("--help"))
        {
            Console.WriteLine("LTail — gerencia o Tailscale deste computador\n\nUso: ltail [--version]\n\nConfigurações: ~/.config/LTail/config.json");
            return 0;
        }
        // já há um aberto: ele vem para a frente, e este sai
        if (Instancia.Chamar()) return 0;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "LTail" })
        .WithInterFont()
        .LogToTrace();
}
