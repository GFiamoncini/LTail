using CommunityToolkit.Mvvm.ComponentModel;
using LTail.Tailscale;

namespace LTail.ViewModels;

/// <summary>
/// Uma chave liga/desliga do "tailscale set". Mexeu na tela, roda o comando; se ele falha, a chave volta. O que
/// vem da consulta entra por <see cref="Sincronizar"/>, que não roda nada.
/// </summary>
public sealed partial class PreferenciaVm(JanelaViewModel dono, string opcao, string titulo, string descricao, Func<Prefs, bool> ler) : ObservableObject
{
    private bool _sincronizando;

    public string Opcao => opcao;
    public string Titulo => titulo;
    public string Descricao => descricao;

    [ObservableProperty] private bool _ligada;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Livre))] private bool _ocupada;
    public bool Livre => !Ocupada;

    public void Sincronizar(Prefs prefs)
    {
        if (!Ocupada) Por(ler(prefs));
    }

    private void Por(bool valor)
    {
        _sincronizando = true;
        Ligada = valor;
        _sincronizando = false;
    }

    /// <summary>A mudança em andamento, para os testes esperarem.</summary>
    internal Task Mudanca { get; private set; } = Task.CompletedTask;

    partial void OnLigadaChanged(bool value)
    {
        if (!_sincronizando) Mudanca = MudarAsync(value);
    }

    private async Task MudarAsync(bool valor)
    {
        Ocupada = true;
        try
        {
            if (!await dono.MudarAsync(null, "set", $"--{opcao}={(valor ? "true" : "false")}")) Por(!valor);
        }
        finally
        {
            Ocupada = false;
        }
    }
}
