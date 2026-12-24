using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Tailscale;

namespace LTail.ViewModels;

/// <param name="Parte">O tamanho da barra, de 0 a 100, sobre a pior das regiões mostradas.</param>
public sealed record Regiao(string Nome, string Latencia, double Parte, bool Preferida);

public sealed record Item(string Nome, string Valor, bool Bom);

public sealed partial class JanelaViewModel
{
    public ObservableCollection<string> AvisosDeSaude { get; } = [];
    public ObservableCollection<Item> Rede { get; } = [];
    public ObservableCollection<Regiao> Regioes { get; } = [];

    [ObservableProperty] private bool _temAvisosDeSaude;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(DiagnosticarCommand))] private bool _diagnosticando;
    [ObservableProperty] private string _textoDoDiagnostico = "";
    private bool PodeDiagnosticar() => !Diagnosticando;

    private void PorAvisosDeSaude(Status status)
    {
        // desligado, o próprio tailscale avisa que está desligado: a situação já diz
        Igualar(AvisosDeSaude, Conectado ? status.Health ?? [] : []);
        TemAvisosDeSaude = AvisosDeSaude.Count > 0;
    }

    [RelayCommand(CanExecute = nameof(PodeDiagnosticar))]
    internal async Task DiagnosticarAsync()
    {
        Diagnosticando = true;
        TextoDoDiagnostico = "Medindo a rede…";
        try
        {
            var medindo = _servico.RodarAsync(["netcheck", "--format=json"], TimeSpan.FromSeconds(40));
            var mapa = await _servico.ObterAsync("derpmap") is { Codigo: 200 } m ? Json.Ler<MapaDerp>(m.Corpo) : null;
            var r = await medindo;
            if (!r.Ok || Json.Ler<Netcheck>(r.Saida) is not { } n)
            {
                TextoDoDiagnostico = "Não consegui medir a rede: " + r.Mensagem;
                return;
            }
            TextoDoDiagnostico = "";
            Igualar(Rede, Itens(n));
            Igualar(Regioes, MontarRegioes(n, mapa));
        }
        finally
        {
            Diagnosticando = false;
        }
    }

    internal static IEnumerable<Item> Itens(Netcheck n)
    {
        yield return new("UDP", n.UDP ? "funciona" : "bloqueado: as conexões vão pelo relay", n.UDP);
        yield return new("IPv4", n.IPv4 ? "sim" : "não", n.IPv4);
        yield return new("IPv6", n.IPv6 ? "sim" : "não", n.IPv6);
        // o NAT que troca a porta a cada destino é o que mais impede a conexão direta
        yield return new("NAT", n.MappingVariesByDestIP switch { true => "difícil para conexão direta", false => "favorável", _ => "não deu para saber" },
            n.MappingVariesByDestIP == false);
        var portas = new[] { (n.UPnP, "UPnP"), (n.PMP, "NAT-PMP"), (n.PCP, "PCP") }.Where(p => p.Item1 == true).Select(p => p.Item2).ToList();
        yield return new("Abertura de porta", portas.Count > 0 ? string.Join(", ", portas) : "o roteador não oferece", portas.Count > 0);
    }

    internal static IEnumerable<Regiao> MontarRegioes(Netcheck n, MapaDerp? mapa)
    {
        var perto = (n.RegionLatency ?? []).OrderBy(r => r.Value).Take(8).ToList();
        if (perto.Count == 0) yield break;
        var pior = Math.Max(1, perto[^1].Value);
        foreach (var (id, ns) in perto)
        {
            var regiao = mapa?.Regions?.GetValueOrDefault(id);
            yield return new(regiao?.RegionName ?? $"Região {id}", (ns / 1e6).ToString("0.0", Formatos.Brasil) + " ms",
                Math.Max(2, 100.0 * ns / pior), id == n.PreferredDERP.ToString());
        }
    }
}
