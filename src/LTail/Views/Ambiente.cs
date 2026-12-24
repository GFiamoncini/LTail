using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using LTail.ViewModels;

namespace LTail.Views;

/// <summary>A área de trabalho de verdade: área de transferência, xdg-open, terminal, os seletores do sistema.</summary>
public sealed class Ambiente(Window janela) : IAmbiente
{
    public async Task CopiarAsync(string texto)
    {
        if (janela.Clipboard is { } area) await area.SetTextAsync(texto);
    }

    public void Abrir(string alvo) => Iniciar("xdg-open", [alvo]);

    public bool AbrirTerminal(string titulo, IReadOnlyList<string> comando)
    {
        // aberto pelo menu, o ~/.local/bin pode não estar no PATH
        var lterm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "lterm");
        return Iniciar(File.Exists(lterm) ? lterm : "lterm", ["-t", titulo, "--", .. comando]) || Iniciar("xdg-terminal-exec", comando);
    }

    public async Task<IReadOnlyList<string>> EscolherArquivosAsync()
    {
        var r = await janela.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Enviar arquivos", AllowMultiple = true });
        return r.Select(a => a.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> EscolherPastaAsync(string atual)
    {
        var r = await janela.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Salvar os arquivos recebidos em",
            SuggestedStartLocation = await janela.StorageProvider.TryGetFolderFromPathAsync(atual),
        });
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public void AplicarTema(string tema) => App.AplicarTema(tema);

    public void Reiniciar(string executavel)
    {
        // o socket sai antes: senão o novo acharia este, que está fechando, o chamaria para a frente e sairia
        Instancia.Parar();
        try
        {
            Servicos.Atualizador.Abrir(executavel, null);
        }
        catch
        {
            if (janela is MainWindow principal) Instancia.Servir(principal.TrazerParaFrente);
            throw;
        }
        janela.Close();
    }

    private static bool Iniciar(string programa, IReadOnlyList<string> args)
    {
        try
        {
            var info = new ProcessStartInfo(programa) { UseShellExecute = false };
            foreach (var a in args) info.ArgumentList.Add(a);
            using var p = Process.Start(info);
            return p is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
