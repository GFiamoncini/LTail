using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using LTail.Tailscale;
using LTail.ViewModels;
using LTail.Views;

[assembly: AvaloniaTestApplication(typeof(LTail.Testes.AppDeTeste))]
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

// os testes são do Linux (sockets, modo dos arquivos)
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace LTail.Testes;

/// <summary>O LTail sem tela de verdade: o Avalonia headless desenhando com o Skia. Nada abre no desktop.</summary>
public static class AppDeTeste
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal static class Isolamento
{
    public static readonly string Pasta = Path.Combine(Path.GetTempPath(), "ltail-testes-" + Environment.ProcessId);

    [ModuleInitializer]
    public static void Iniciar()
    {
        Directory.CreateDirectory(Pasta);
        Environment.SetEnvironmentVariable("LTAIL_HOME", Pasta);
        BotoesDoGnome.LerLayout = () => "appmenu:minimize,maximize,close";
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Pasta, true); } catch (IOException) { }
        };
    }
}

/// <summary>
/// Um tailscaled de mentira: guarda o estado, anota os comandos e muda como o de verdade mudaria. Nenhum teste
/// roda o tailscale do usuário (o DeVerdadeTests usa outro tailscaled, e só se pedirem).
/// </summary>
internal sealed class ServicoFalso : IServico
{
    public readonly List<string> Comandos = [];
    public string Estado = "Running";
    public string? AuthURL;
    public bool Operador = true, Parado, Autoriza = true;
    public bool Dns = true, Escudo;
    public string Rotas = "[]", Hostname = "", Saida = "";
    public string Arquivos = "[]";
    public string Contas = "[]";
    public Func<string, Resultado?>? Responder;
    public TaskCompletionSource<Resultado>? Pendente;
    /// <summary>Segura as consultas até o teste soltar.</summary>
    public TaskCompletionSource? Trava;

    public async Task<(int, string)?> ObterAsync(string caminho, CancellationToken parar = default)
    {
        // o que vai responder é o estado de quando a consulta chegou
        (int, string)? r = Parado ? null : caminho switch
        {
            "status" => (200, Status()),
            "prefs" => (200, $$$"""{"CorpDNS":{{{B(Dns)}}},"ShieldsUp":{{{B(Escudo)}}},"Hostname":"{{{Hostname}}}","AdvertiseRoutes":{{{Rotas}}},"OperatorUser":"{{{(Operador ? Environment.UserName : "")}}}","AutoUpdate":{"Check":true,"Apply":true}}"""),
            "files/" => Operador ? (200, Arquivos) : (403, "file access denied"),
            "derpmap" => (200, """{"Regions":{"11":{"RegionCode":"sao","RegionName":"São Paulo"},"1":{"RegionCode":"nyc","RegionName":"New York City"},"10":{"RegionCode":"mia","RegionName":"Miami"}}}"""),
            _ => (404, ""),
        };
        if (Trava is { } t) await t.Task;
        return r;
    }

    public Task<(int, string)?> EnviarAsync(HttpMethod metodo, string caminho, string? json = null)
    {
        Comandos.Add($"{metodo} {caminho}");
        (int, string)? r = Operador ? (caminho == "prefs" ? 200 : 204, "") : (403, "prefs write access denied");
        if (Operador && caminho == "login-interactive") AuthURL = "https://login.tailscale.com/a/x";
        return Task.FromResult(r);
    }

    private static string B(bool v) => v ? "true" : "false";

    private string Status() => $$$"""
        {"Version":"1.106.6-1-t30c5","BackendState":"{{{Estado}}}","AuthURL":"{{{AuthURL}}}",
         "Self":{"ID":"eu","HostName":"Meu-PC","DNSName":"meu-pc.exemplo.ts.net.","OS":"linux","UserID":1,"TailscaleIPs":["100.64.0.1","fd7a::1"],"Relay":"sao","Online":true,"KeyExpiry":"2027-06-22T13:17:49Z"},
         "Health":["Um aviso de exemplo do Tailscale."],
         "CurrentTailnet":{"Name":"pessoa@exemplo.com","MagicDNSSuffix":"exemplo.ts.net"},
         "User":{"1":{"LoginName":"pessoa@exemplo.com","DisplayName":"Pessoa Exemplo"}},
         "Peer":{
          "a":{"ID":"win","HostName":"notebook","DNSName":"notebook.exemplo.ts.net.","OS":"windows","UserID":1,"TailscaleIPs":["100.64.0.2","fd7a::2"],"LastSeen":"{{{DateTimeOffset.UtcNow.AddDays(-8):O}}}","Online":false,"TaildropTarget":5},
          "b":{"ID":"pi","HostName":"PI","DNSName":"servidor.exemplo.ts.net.","OS":"linux","UserID":1,"TailscaleIPs":["100.64.0.3","fd7a::3"],"LastSeen":"0001-01-01T00:00:00Z","Online":true,"Active":true,"CurAddr":"192.168.1.20:41641","RxBytes":7340032,"TxBytes":15360,"TaildropTarget":1,"ExitNodeOption":true,"ExitNode":{{{B(Saida == "100.64.0.3")}}} },
          "c":{"ID":"cel","HostName":"Celular X","DNSName":"celular.exemplo.ts.net.","OS":"android","UserID":1,"TailscaleIPs":["100.64.0.4","fd7a::4"],"LastSeen":"0001-01-01T00:00:00Z","Online":true,"Active":true,"Relay":"sao","TaildropTarget":1} } }
        """;

    public async Task<Resultado> RodarAsync(IReadOnlyList<string> args, TimeSpan prazo, CancellationToken parar = default)
    {
        var linha = string.Join(' ', args);
        Comandos.Add(linha);
        if (Responder?.Invoke(linha) is { } r) return r;
        if (linha.StartsWith("switch --list")) return Operador ? new(0, Contas, "") : Negado;
        if (args[0] is "ping" or "netcheck") return new(0, "", "");
        if (!Operador) return Negado;
        if (Pendente is { } p) return await p.Task.WaitAsync(parar).ContinueWith(t => t.IsCanceled ? new Resultado(-1, "", "Cancelado.") : t.Result);
        foreach (var a in args)
        {
            if (a.StartsWith("--shields-up=")) Escudo = a.EndsWith("true");
            if (a.StartsWith("--accept-dns=")) Dns = a.EndsWith("true");
            if (a.StartsWith("--exit-node=")) Saida = a[12..];
            if (a.StartsWith("--hostname=")) Hostname = a[11..];
            if (a.StartsWith("--advertise-routes=")) Rotas = System.Text.Json.JsonSerializer.Serialize(a[19..].Split(',', StringSplitOptions.RemoveEmptyEntries));
        }
        if (args[0] == "down") Estado = "Stopped";
        if (args[0] == "up") Estado = "Running";
        return new(0, "", "");
    }

    private static readonly Resultado Negado = new(1, "", "Access denied: checkprefs access denied\n\nTo not require root, use 'sudo tailscale set --operator=$USER' once.");

    public Task<Resultado> AutorizarAsync()
    {
        Comandos.Add("AUTORIZAR");
        Operador |= Autoriza;
        return Task.FromResult(Autoriza ? new Resultado(0, "", "") : new Resultado(126, "", "dismissed"));
    }

    public Task<Resultado> IniciarServicoAsync()
    {
        Parado = false;
        return Task.FromResult(new Resultado(0, "", ""));
    }
}

internal sealed class AmbienteFalso : IAmbiente
{
    public string Area = "", Tema = "";
    public readonly List<string> Abertos = [], Terminais = [];
    public List<string> Arquivos = [];
    public Task CopiarAsync(string texto) { Area = texto; return Task.CompletedTask; }
    public void Abrir(string alvo) => Abertos.Add(alvo);
    public bool AbrirTerminal(string titulo, IReadOnlyList<string> comando) { Terminais.Add(string.Join(' ', comando)); return true; }
    public Task<IReadOnlyList<string>> EscolherArquivosAsync() => Task.FromResult<IReadOnlyList<string>>(Arquivos);
    public Task<string?> EscolherPastaAsync(string atual) => Task.FromResult<string?>(null);
    public void AplicarTema(string tema) => Tema = tema;
    public readonly List<string> Reinicios = [];
    public void Reiniciar(string executavel) => Reinicios.Add(executavel);
}
