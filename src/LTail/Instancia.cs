using System.Net.Sockets;
using Avalonia.Threading;

namespace LTail;

/// <summary>
/// Uma janela só por usuário: a primeira escuta num socket em $XDG_RUNTIME_DIR, e o ltail aberto de novo só a
/// chama para a frente. Mais simples que a do LTerm: não há pedido para entregar, a conexão já é o recado.
/// </summary>
public static class Instancia
{
    private static Socket? _escuta;

    private static string Caminho
    {
        get
        {
            if (Environment.GetEnvironmentVariable("LTAIL_HOME") is { Length: > 0 } home) return Path.Combine(home, "ltail.sock");
            var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            return Path.Combine(string.IsNullOrEmpty(runtime) || !Directory.Exists(runtime) ? Path.GetTempPath() : runtime, "ltail.sock");
        }
    }

    public static bool Chamar()
    {
        if (!File.Exists(Caminho)) return false;
        try
        {
            using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Connect(new UnixDomainSocketEndPoint(Caminho));
            // espera a resposta: sem ela, a outra pode ter travado
            s.ReceiveTimeout = 3000;
            return s.Receive(new byte[1]) > 0;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public static void Servir(Action chamada)
    {
        try
        {
            // ninguém atendeu em Chamar: o socket que estiver aí é de um LTail que morreu
            File.Delete(Caminho);
            var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Bind(new UnixDomainSocketEndPoint(Caminho));
            s.Listen(4);
            _escuta = s;
        }
        catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException)
        {
            return; // sem o socket, cada ltail abre a sua janela
        }
        new Thread(() =>
        {
            while (_escuta is { } escuta)
            {
                try
                {
                    using var c = escuta.Accept();
                    Dispatcher.UIThread.Post(chamada);
                    c.Send([1]);
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException)
                {
                    if (_escuta is null) return;
                }
            }
        }) { IsBackground = true, Name = "instância" }.Start();
    }

    public static void Parar()
    {
        if (Interlocked.Exchange(ref _escuta, null) is not { } s) return;
        s.Dispose();
        try { File.Delete(Caminho); }
        catch (IOException) { }
    }
}
