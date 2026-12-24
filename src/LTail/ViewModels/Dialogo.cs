using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LTail.ViewModels;

/// <summary>Uma pergunta por cima da janela, como as do LTerm: confirmar, ou pedir um texto.</summary>
public sealed partial class Dialogo : ObservableObject
{
    private readonly TaskCompletionSource<bool> _resposta = new();

    public required string Titulo { get; init; }
    public required string Mensagem { get; init; }
    public required string Ok { get; init; }
    public bool Perigo { get; init; }
    public bool PedeTexto { get; init; }
    public string? Dica { get; init; }
    [ObservableProperty] private string? _texto;

    public Task<bool> Resposta => _resposta.Task;

    [RelayCommand] private void Confirmar() => _resposta.TrySetResult(true);
    [RelayCommand] private void Cancelar() => _resposta.TrySetResult(false);
}
