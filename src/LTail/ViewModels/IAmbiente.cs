namespace LTail.ViewModels;

/// <summary>O que é da área de trabalho, e não do Tailscale. A janela faz de verdade; os testes, de mentira.</summary>
public interface IAmbiente
{
    Task CopiarAsync(string texto);
    /// <summary>Abre um endereço no navegador ou uma pasta no gerenciador de arquivos.</summary>
    void Abrir(string alvo);
    /// <summary>Um terminal com este comando (o LTerm, se houver). False se não achou nenhum.</summary>
    bool AbrirTerminal(string titulo, IReadOnlyList<string> comando);
    Task<IReadOnlyList<string>> EscolherArquivosAsync();
    Task<string?> EscolherPastaAsync(string atual);
    void AplicarTema(string tema);
    /// <summary>Abre este executável e fecha o LTail de agora. Estoura se não conseguiu abrir (e então nada fecha).</summary>
    void Reiniciar(string executavel);
}
