using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Tailscale;

namespace LTail.ViewModels;

public sealed partial class JanelaViewModel
{
    internal static readonly string[] Temas = ["escuro", "claro", "sistema"];

    public IReadOnlyList<PreferenciaVm> Preferencias { get; private set; } = [];

    // o que o Tailscale tem agora: o campo só acompanha a consulta enquanto não foi mexido
    private string _hostnameLido = "", _rotasLidas = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SalvarHostnameCommand))] private string _hostname = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SalvarRotasCommand))] private string _rotas = "";

    [ObservableProperty] private int _tema;
    public IReadOnlyList<string> NomesDosTemas { get; } = ["Escuro", "Claro", "Sistema"];

    partial void OnTemaChanged(int value)
    {
        if (value < 0 || value >= Temas.Length) return;
        _config.Tema = Temas[value];
        _config.Gravar();
        _ambiente.AplicarTema(_config.Tema);
    }

    private void MontarPreferencias()
    {
        Preferencias =
        [
            new(this, "accept-dns", "Usar o DNS da rede", "Alcança os dispositivos pelo nome (MagicDNS) e usa o DNS configurado no painel.", p => p.CorpDNS),
            new(this, "accept-routes", "Aceitar rotas de outros dispositivos", "Alcança as redes locais que outros dispositivos anunciam.", p => p.RouteAll),
            new(this, "shields-up", "Bloquear conexões de entrada", "Os outros dispositivos deixam de alcançar este; daqui para eles continua igual.", p => p.ShieldsUp),
            new(this, "ssh", "Servidor SSH do Tailscale", "Quem a política da rede permitir entra neste computador por SSH, sem chave nem senha.", p => p.RunSSH),
            new(this, "auto-update", "Atualizar o Tailscale sozinho", "Instala a versão nova quando ela sai.", p => p.AutoUpdate?.Apply == true),
        ];
        AcessoALan = new(this, "exit-node-allow-lan-access", "Manter o acesso à rede local",
            "Com um nó de saída em uso, impressora, roteador e o resto da casa continuam ao alcance.", p => p.ExitNodeAllowLANAccess);
        OferecerSaida = new(this, "advertise-exit-node", "Oferecer este computador como nó de saída",
            "Os outros dispositivos podem sair para a internet por aqui. Precisa ser aprovado no painel do Tailscale.", p => p.OfereceSaida);
    }

    private void PorPreferencias(Prefs prefs)
    {
        foreach (var p in Preferencias.Append(AcessoALan).Append(OferecerSaida)) p.Sincronizar(prefs);

        var hostname = prefs.Hostname ?? "";
        var mexido = Hostname != _hostnameLido;
        _hostnameLido = hostname;
        if (!mexido) Hostname = hostname;
        SalvarHostnameCommand.NotifyCanExecuteChanged();

        mexido = Rotas != _rotasLidas;
        _rotasLidas = prefs.Rotas;
        if (!mexido) Rotas = prefs.Rotas;
        SalvarRotasCommand.NotifyCanExecuteChanged();
    }

    private bool HostnameMudou() => (Hostname ?? "").Trim() != _hostnameLido;
    private bool RotasMudaram() => NormalizarRotas(Rotas) != NormalizarRotas(_rotasLidas);

    internal static string NormalizarRotas(string? rotas) =>
        string.Join(",", (rotas ?? "").Split([',', ' ', ';', '\n'], StringSplitOptions.RemoveEmptyEntries));

    [RelayCommand(CanExecute = nameof(HostnameMudou))]
    private async Task SalvarHostnameAsync()
    {
        Hostname = (Hostname ?? "").Trim();
        await MudarAsync("Nome salvo.", "set", $"--hostname={Hostname}");
    }

    [RelayCommand(CanExecute = nameof(RotasMudaram))]
    private async Task SalvarRotasAsync()
    {
        // o tailscale confere os endereços, e mantém o nó de saída se ele estiver oferecido
        if (!await MudarAsync("Rotas salvas. Elas só valem depois de aprovadas no painel do Tailscale.", "set", $"--advertise-routes={NormalizarRotas(Rotas)}")) return;
        Rotas = _rotasLidas;
    }
}
