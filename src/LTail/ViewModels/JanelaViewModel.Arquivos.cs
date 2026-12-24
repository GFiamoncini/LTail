using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Tailscale;

namespace LTail.ViewModels;

public sealed record Recebido(string Nome, string Tamanho);

public sealed partial class JanelaViewModel
{
    private CancellationTokenSource? _envio;

    public ObservableCollection<Recebido> Recebidos { get; } = [];

    [ObservableProperty] private string _textoDosRecebidos = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ReceberCommand))] private bool _temRecebidos;
    [ObservableProperty] private string _pastaDeRecebidos;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Enviando))] private string _textoDoEnvio = "";
    public bool Enviando => TextoDoEnvio.Length > 0;

    private string PastaInicial()
    {
        if (_config.PastaDeRecebidos is { Length: > 0 } p && Directory.Exists(p)) return p;
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return PastaDeDownloads(casa) ?? casa;
    }

    /// <summary>A pasta de downloads do usuário (~/Downloads, ou o nome traduzido), pelo user-dirs.dirs.</summary>
    private static string? PastaDeDownloads(string casa)
    {
        try
        {
            var linha = File.ReadLines(Path.Combine(casa, ".config", "user-dirs.dirs")).FirstOrDefault(l => l.StartsWith("XDG_DOWNLOAD_DIR=", StringComparison.Ordinal));
            var pasta = linha?.Split('=', 2)[1].Trim('"').Replace("$HOME", casa);
            if (Directory.Exists(pasta)) return pasta;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        var padrao = Path.Combine(casa, "Downloads");
        return Directory.Exists(padrao) ? padrao : null;
    }

    internal async Task EnviarArquivosAsync(DispositivoVm d)
    {
        if (Enviando)
        {
            Avisar("Já há um envio em andamento.");
            return;
        }
        var arquivos = await _ambiente.EscolherArquivosAsync();
        if (arquivos.Count == 0) return;
        var oQue = arquivos.Count == 1 ? Path.GetFileName(arquivos[0]) : $"{arquivos.Count} arquivos";
        using var parar = _envio = new CancellationTokenSource();
        TextoDoEnvio = $"Enviando {oQue} para {d.Nome}…";
        try
        {
            // o destino leva dois-pontos no fim, como no scp
            await MudarAsync($"{oQue} enviado para {d.Nome}.", TimeSpan.FromHours(6), parar.Token,
                ["file", "cp", "--update-interval=0", .. arquivos, d.Ip + ":"]);
        }
        finally
        {
            _envio = null;
            TextoDoEnvio = "";
        }
    }

    [RelayCommand] private void CancelarEnvio() => _envio?.Cancel();

    [RelayCommand]
    internal async Task LerRecebidosAsync()
    {
        var r = await _servico.ObterAsync("files/");
        var lista = r is { Codigo: 200 } ok ? Json.Ler<List<ArquivoRecebido>>(ok.Corpo) ?? [] : [];
        Igualar(Recebidos, lista.Select(a => new Recebido(a.Name, Formatos.Tamanho(a.Size))));
        TemRecebidos = Recebidos.Count > 0;
        TextoDosRecebidos = TemRecebidos ? ""
            : r is { Codigo: 200 } ? "Nenhum arquivo esperando."
            : r is { Codigo: 403 } ? "Para ver e receber arquivos, autorize seu usuário."
            : "Não consegui ler a caixa de entrada.";
    }

    [RelayCommand(CanExecute = nameof(TemRecebidos))]
    private async Task ReceberAsync()
    {
        // "rename": um arquivo de mesmo nome na pasta nunca é trocado
        if (await MudarAsync($"Arquivos salvos em {PastaDeRecebidos}.", TimeSpan.FromMinutes(30), default,
                ["file", "get", "--conflict=rename", PastaDeRecebidos]))
            _ambiente.Abrir(PastaDeRecebidos);
        await LerRecebidosAsync();
    }

    [RelayCommand]
    private async Task TrocarPastaAsync()
    {
        if (await _ambiente.EscolherPastaAsync(PastaDeRecebidos) is not { } pasta) return;
        PastaDeRecebidos = _config.PastaDeRecebidos = pasta;
        _config.Gravar();
    }

    [RelayCommand] private void AbrirPasta() => _ambiente.Abrir(PastaDeRecebidos);
}
