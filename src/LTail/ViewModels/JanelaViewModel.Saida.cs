using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LTail.ViewModels;

public sealed partial class JanelaViewModel
{
    /// <summary>O nome do nó por onde sai o tráfego, ou null (sai direto).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UsaSaida), nameof(TextoDaSaida))] private string? _saidaEmUso;
    [ObservableProperty] private bool _semNosDeSaida;

    public bool UsaSaida => SaidaEmUso is not null;
    public string TextoDaSaida => SaidaEmUso is { } nome
        ? $"Todo o tráfego de internet deste computador sai por {nome}."
        : "O tráfego de internet sai direto por este computador.";

    public PreferenciaVm AcessoALan { get; private set; } = null!;
    public PreferenciaVm OferecerSaida { get; private set; } = null!;

    private void PorSaida()
    {
        SaidaEmUso = _porId.Values.FirstOrDefault(d => d.EhSaida)?.Nome;
        SemNosDeSaida = NosDeSaida.Count == 0;
    }

    [RelayCommand]
    private Task UsarSaida(DispositivoVm d) => MudarAsync($"Saindo para a internet por {d.Nome}.", "set", $"--exit-node={d.Ip}");

    [RelayCommand]
    private Task SairDireto() => MudarAsync("Saindo para a internet direto.", "set", "--exit-node=");
}
