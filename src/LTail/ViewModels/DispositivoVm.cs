using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Controls;
using LTail.Tailscale;

namespace LTail.ViewModels;

/// <summary>Um dispositivo da rede na lista. O mesmo objeto segue vivo entre as consultas, e só os dados trocam.</summary>
public sealed partial class DispositivoVm(JanelaViewModel dono, string id) : ObservableObject
{
    public string Id => id;

    [ObservableProperty] private string _nome = "";
    /// <summary>O nome que a máquina se dá, quando não é o da rede.</summary>
    [ObservableProperty] private string _apelido = "";
    [ObservableProperty] private string _glifo = Glifos.Computador;
    [ObservableProperty] private string _ip = "";
    [ObservableProperty] private string _ipv6 = "";
    [ObservableProperty] private string _nomeCompleto = "";
    [ObservableProperty] private string _detalhe = "";
    [ObservableProperty] private string _trafego = "";
    [ObservableProperty] private string _dono = "";
    [ObservableProperty] private bool _online;
    [ObservableProperty] private bool _temSsh;
    [ObservableProperty] private bool _ehSaida;
    [ObservableProperty] private bool _podeSerSaida;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(EnviarCommand))] private bool _recebeArquivos;
    [ObservableProperty] private string _porQueNaoRecebe = "";
    [ObservableProperty] private string _ping = "";

    public void Atualizar(No no, string dono, DateTimeOffset agora)
    {
        NomeCompleto = (no.DNSName ?? "").TrimEnd('.');
        var curto = NomeCompleto.Split('.')[0];
        Nome = curto.Length > 0 ? curto : no.HostName ?? id;
        Apelido = string.Equals(no.HostName, Nome, StringComparison.OrdinalIgnoreCase) ? "" : no.HostName ?? "";
        var os = no.OS?.ToLowerInvariant() ?? "";
        Glifo = os switch
        {
            "android" or "ios" => Glifos.Celular,
            "windows" or "macos" => Glifos.Computador,
            _ => Glifos.Servidor,
        };
        Ip = no.TailscaleIPs?.FirstOrDefault(i => !i.Contains(':')) ?? no.TailscaleIPs?.FirstOrDefault() ?? "";
        Ipv6 = no.TailscaleIPs?.FirstOrDefault(i => i.Contains(':')) ?? "";
        Online = no.Online;
        EhSaida = no.ExitNode;
        PodeSerSaida = no.ExitNodeOption;
        TemSsh = os is not ("android" or "ios" or "tvos");
        Dono = dono;

        var visto = Formatos.Ha(no.LastSeen, agora);
        var conexao = !no.Online ? (visto.Length > 0 ? $"visto {visto}" : "desligado")
            : !string.IsNullOrEmpty(no.CurAddr) ? "conexão direta"
            : no.Active ? $"pelo relay {no.Relay}"
            : "online";
        Detalhe = string.Join(" · ", new[] { Formatos.Sistema(no.OS), conexao }.Where(t => t.Length > 0));
        Trafego = no.RxBytes + no.TxBytes == 0 ? "" : $"↓ {Formatos.Tamanho(no.RxBytes)}  ↑ {Formatos.Tamanho(no.TxBytes)}";

        RecebeArquivos = no.TaildropTarget == 1;
        PorQueNaoRecebe = no.TaildropTarget switch
        {
            1 => "",
            5 => "desligado",
            7 => "o sistema dele não recebe arquivos",
            9 => "é de outro usuário",
            _ => "não pode receber agora",
        };
        if (!no.Online) Ping = "";
    }

    public bool Combina(string filtro) => filtro.Length == 0
        || new[] { Nome, Apelido, Ip, Ipv6, Detalhe, Dono }.Any(t => t.Contains(filtro, StringComparison.CurrentCultureIgnoreCase));

    [RelayCommand] private Task CopiarIp() => dono.CopiarAsync(Ip);
    [RelayCommand] private Task CopiarIpv6() => dono.CopiarAsync(Ipv6);
    [RelayCommand] private Task CopiarNome() => dono.CopiarAsync(NomeCompleto);
    [RelayCommand] private Task Ssh() => dono.AbrirSshAsync(this);
    [RelayCommand(CanExecute = nameof(RecebeArquivos))] private Task Enviar() => dono.EnviarArquivosAsync(this);
    [RelayCommand] private Task Pingar() => dono.PingarAsync(this);
}
