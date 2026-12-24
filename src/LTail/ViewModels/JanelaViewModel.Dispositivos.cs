using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Tailscale;

namespace LTail.ViewModels;

public sealed partial class JanelaViewModel
{
    private readonly Dictionary<string, DispositivoVm> _porId = [];

    /// <summary>Este computador.</summary>
    public DispositivoVm Este { get; }

    /// <summary>Os outros dispositivos que passam no filtro: os ligados antes, por nome.</summary>
    public ObservableCollection<DispositivoVm> Dispositivos { get; } = [];
    /// <summary>Todos os que podem ser alvo de arquivos, na mesma ordem.</summary>
    public ObservableCollection<DispositivoVm> Destinos { get; } = [];
    public ObservableCollection<DispositivoVm> NosDeSaida { get; } = [];

    [ObservableProperty] private string _filtro = "";
    [ObservableProperty] private string _resumo = "";
    [ObservableProperty] private string _semDispositivos = "";
    [ObservableProperty] private bool _temEste;

    partial void OnFiltroChanged(string value) => Filtrar();

    private void PorDispositivos(Status status)
    {
        var agora = DateTimeOffset.Now;
        string Dono(No n) => status.User?.GetValueOrDefault(n.UserID.ToString())?.LoginName ?? "";

        TemEste = status.Self is { TailscaleIPs.Count: > 0 };
        if (status.Self is { } eu)
        {
            // desligado, o próprio computador vem como "nunca visto": a situação já diz o que há
            Este.Atualizar(eu, Dono(eu), agora);
            Este.Detalhe = string.Join(" · ", new[] { Formatos.Sistema(eu.OS), string.IsNullOrEmpty(eu.Relay) ? "" : $"relay {eu.Relay}" }.Where(t => t.Length > 0));
        }

        var peers = (status.Peer ?? []).Values.ToList();
        foreach (var sumiu in _porId.Keys.Except(peers.Select(p => p.ID)).ToList()) _porId.Remove(sumiu);
        foreach (var p in peers)
        {
            if (!_porId.TryGetValue(p.ID, out var vm)) _porId[p.ID] = vm = new DispositivoVm(this, p.ID);
            vm.Atualizar(p, status.Self?.UserID == p.UserID ? "" : Dono(p), agora);
        }
        var ligados = _porId.Values.Count(d => d.Online);
        Resumo = _porId.Count == 0 ? "" : $"{_porId.Count} {(_porId.Count == 1 ? "outro dispositivo" : "outros dispositivos")} · {ligados} online";
        Filtrar();
        Igualar(Destinos, Ordenados());
        Igualar(NosDeSaida, Ordenados().Where(d => d.PodeSerSaida || d.EhSaida));
        PorSaida();
    }

    private IEnumerable<DispositivoVm> Ordenados() =>
        _porId.Values.OrderByDescending(d => d.Online).ThenBy(d => d.Nome, StringComparer.CurrentCultureIgnoreCase);

    private void Filtrar()
    {
        Igualar(Dispositivos, Ordenados().Where(d => d.Combina(Filtro.Trim())));
        SemDispositivos = Dispositivos.Count > 0 ? ""
            : _porId.Count > 0 ? "Nenhum dispositivo com esse filtro."
            : Conectado ? "Nenhum outro dispositivo nesta rede ainda. Instale o Tailscale nele e entre com a mesma conta."
            : "";
    }

    /// <summary>Só mexe na lista quando ela muda: refazer a cada consulta fecharia o menu aberto num item.</summary>
    internal static void Igualar<T>(ObservableCollection<T> lista, IEnumerable<T> nova)
    {
        var alvo = nova.ToList();
        if (lista.SequenceEqual(alvo)) return;
        lista.Clear();
        foreach (var x in alvo) lista.Add(x);
    }

    internal async Task PingarAsync(DispositivoVm d)
    {
        d.Ping = "ping…";
        // até 4 tentativas, ou até achar o caminho direto. O código é 1 quando só chega pelo relay: vale a resposta
        var r = await _servico.RodarAsync(["ping", "--c=4", "--timeout=3s", d.Ip], TimeSpan.FromSeconds(25));
        d.Ping = Formatos.Ping(r.Saida) is { } resposta ? resposta : "não respondeu ao ping";
    }

    internal async Task AbrirSshAsync(DispositivoVm d)
    {
        var pergunta = new Dialogo
        {
            Titulo = $"SSH em {d.Nome}",
            Mensagem = "Usuário no outro computador:",
            Ok = "Abrir",
            PedeTexto = true,
            Texto = _config.UsuariosDeSsh.GetValueOrDefault(d.Id) ?? Servico.UsuarioAtual,
        };
        if (!await PerguntarAsync(pergunta)) return;
        var usuario = (pergunta.Texto ?? "").Trim();
        if (!Formatos.UsuarioDeSsh().IsMatch(usuario))
        {
            Avisar("Esse nome de usuário não serve para o SSH.", erro: true);
            return;
        }
        _config.UsuariosDeSsh[d.Id] = usuario;
        _config.Gravar();
        // pelo IP: funciona também com o DNS do Tailscale desligado
        if (!_ambiente.AbrirTerminal(d.Nome, ["ssh", $"{usuario}@{d.Ip}"]))
            Avisar("Não achei um terminal para abrir (procurei o LTerm e o xdg-terminal-exec).", erro: true);
    }

    [RelayCommand] private void AbrirPainel() => _ambiente.Abrir("https://login.tailscale.com/admin/machines");
}
