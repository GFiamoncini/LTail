using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace LTail.Tailscale;

/// <summary>O que um comando respondeu. <see cref="Saida"/> é o stdout, <see cref="Erro"/> o stderr.</summary>
public sealed record Resultado(int Codigo, string Saida, string Erro)
{
    public bool Ok => Codigo == 0;

    /// <summary>O tailscaled só deixa mudar as coisas o root e o "operator" (tailscale set --operator).</summary>
    public bool SemPermissao => !Ok && (Erro + Saida).Contains("access denied", StringComparison.OrdinalIgnoreCase);

    public string Mensagem => Erro.Trim() is { Length: > 0 } e ? e
        : Saida.Trim() is { Length: > 0 } s ? s : $"O comando terminou com o código {Codigo}.";
}

public interface IServico
{
    /// <summary>GET na LocalAPI do tailscaled. Null quando o serviço não atende.</summary>
    Task<(int Codigo, string Corpo)?> ObterAsync(string caminho, CancellationToken parar = default);

    /// <summary>POST ou PATCH na LocalAPI. Só o login usa: o resto muda pela linha de comando.</summary>
    Task<(int Codigo, string Corpo)?> EnviarAsync(HttpMethod metodo, string caminho, string? json = null);

    /// <summary>Roda o tailscale com estes argumentos.</summary>
    Task<Resultado> RodarAsync(IReadOnlyList<string> args, TimeSpan prazo, CancellationToken parar = default);

    /// <summary>Faz do usuário atual o "operator", com a senha pedida pela janela do sistema (pkexec).</summary>
    Task<Resultado> AutorizarAsync();

    /// <summary>Inicia o tailscaled pelo systemd (a senha, se precisar, é a janela do sistema que pede).</summary>
    Task<Resultado> IniciarServicoAsync();
}

/// <summary>
/// O tailscaled desta máquina. Ler é pela LocalAPI, no socket (barato: o app consulta a cada poucos segundos, e
/// não precisa de permissão). Mudar é pela linha de comando do tailscale, que faz as conferências dela; menos entrar na
/// conta, que o "tailscale up" recusa quando há preferência fora do padrão (ver EntrarCommand).
/// </summary>
public sealed class Servico : IServico
{
    private const string SocketPadrao = "/run/tailscale/tailscaled.sock";
    private readonly string _socket;
    private readonly HttpClient _http;

    /// <param name="socket">Outro tailscaled (LTAIL_SOCKET): o dos testes, nunca o do usuário.</param>
    public Servico(string? socket = null)
    {
        _socket = string.IsNullOrEmpty(socket) ? SocketPadrao : socket;
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectCallback = async (_, parar) =>
            {
                var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await s.ConnectAsync(new UnixDomainSocketEndPoint(_socket), parar);
                    return new NetworkStream(s, ownsSocket: true);
                }
                catch
                {
                    s.Dispose();
                    throw;
                }
            },
        })
        {
            // o nome que o tailscaled exige no Host
            BaseAddress = new Uri("http://local-tailscaled.sock/localapi/v0/"),
            Timeout = TimeSpan.FromSeconds(8),
        };
    }

    public static string UsuarioAtual => Environment.UserName;

    public async Task<(int Codigo, string Corpo)?> ObterAsync(string caminho, CancellationToken parar = default)
    {
        try
        {
            using var r = await _http.GetAsync(caminho, parar);
            return ((int)r.StatusCode, await r.Content.ReadAsStringAsync(parar));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<(int Codigo, string Corpo)?> EnviarAsync(HttpMethod metodo, string caminho, string? json = null)
    {
        try
        {
            using var pedido = new HttpRequestMessage(metodo, caminho);
            if (json is not null) pedido.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var r = await _http.SendAsync(pedido);
            return ((int)r.StatusCode, await r.Content.ReadAsStringAsync());
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    public Task<Resultado> RodarAsync(IReadOnlyList<string> args, TimeSpan prazo, CancellationToken parar = default) =>
        ProcessoAsync("tailscale", _socket == SocketPadrao ? args : [$"--socket={_socket}", .. args], prazo, parar);

    public Task<Resultado> AutorizarAsync() => ProcessoAsync("pkexec",
        [CaminhoDoTailscale(), "set", $"--operator={UsuarioAtual}"], TimeSpan.FromMinutes(3), default);

    public Task<Resultado> IniciarServicoAsync() =>
        ProcessoAsync("systemctl", ["start", "tailscaled"], TimeSpan.FromMinutes(3), default);

    // o pkexec limpa o PATH: vai o caminho inteiro
    private static string CaminhoDoTailscale() =>
        new[] { "/usr/bin/tailscale", "/usr/local/bin/tailscale", "/usr/sbin/tailscale" }.FirstOrDefault(File.Exists) ?? "/usr/bin/tailscale";

    private static async Task<Resultado> ProcessoAsync(string programa, IReadOnlyList<string> args, TimeSpan prazo, CancellationToken parar)
    {
        var info = new ProcessStartInfo(programa)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        Process p;
        try
        {
            p = Process.Start(info)!;
        }
        catch (Win32Exception)
        {
            return new Resultado(127, "", $"O comando “{programa}” não está instalado.");
        }
        using (p)
        {
            // sem ninguém para responder: uma pergunta do tailscale vira "não", em vez de esperar para sempre
            p.StandardInput.Close();
            var saida = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var erro = p.StandardError.ReadToEndAsync(CancellationToken.None);
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(parar);
            limite.CancelAfter(prazo);
            try
            {
                await p.WaitForExitAsync(limite.Token);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                return new Resultado(-1, "", parar.IsCancellationRequested ? "Cancelado." : "O tailscale demorou demais para responder.");
            }
            return new Resultado(p.ExitCode, await saida, await erro);
        }
    }
}
