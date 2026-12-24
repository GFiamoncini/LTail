using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Servicos;

namespace LTail.ViewModels;

/// <summary>De onde vem a atualização: o GitHub e o executável de verdade, ou os de mentira dos testes.</summary>
public sealed class FonteDeAtualizacao
{
    public Func<string> VersaoEmUso { get; init; } = () => Atualizador.VersaoEmUso;
    public Func<Task<Release?>> Consultar { get; init; } = () => Atualizador.UltimaReleaseAsync();
    public Func<ArquivoDaRelease, string, IProgress<double>, Task<string>> Baixar { get; init; } =
        (arquivo, pasta, progresso) => Atualizador.BaixarAsync(arquivo, pasta, progresso);
    public Func<bool> PodeTrocar { get; init; } = Atualizador.PodeTrocarSozinho;
    public Func<string?> Executavel { get; init; } = () => Atualizador.Executavel;
}

/// <summary>
/// A atualização do LTail, como a do LTerm: uma vez por dia (e quando se pede) consulta a última release; havendo
/// versão nova, aparece a pílula na lateral. O clique baixa e troca o executável, sem reiniciar, e a pílula passa a
/// "Reiniciar para a 1.0.0.N".
/// </summary>
public sealed partial class JanelaViewModel
{
    private readonly FonteDeAtualizacao _fonte;
    private Release? _disponivel;
    // a tag já trocada no disco, esperando o LTail reabrir
    private string? _instalada;
    private bool _baixando;

    /// <summary>O texto da pílula da lateral; null a esconde.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemPilula))] private string? _pilula;
    public bool TemPilula => Pilula is not null;

    [ObservableProperty] private bool _avisarAtualizacao;
    [ObservableProperty] private string _textoDaAtualizacao = "";

    partial void OnAvisarAtualizacaoChanged(bool value)
    {
        _config.AvisarAtualizacao = value;
        _config.Gravar();
    }

    private void PorPilula() =>
        Pilula = _instalada is { } feita ? $"Reiniciar para a {feita}" : _disponivel is { } r ? $"Atualização {r.Tag}" : null;

    [RelayCommand]
    private async Task ProcurarAtualizacaoAsync()
    {
        TextoDaAtualizacao = "Procurando…";
        TextoDaAtualizacao = await VerificarAtualizacaoAsync(pedida: true);
    }

    /// <summary>Consulta (sem ser pedida, no máximo uma vez por dia) e devolve o que dizer. Automática, a falha passa calada.</summary>
    public async Task<string> VerificarAtualizacaoAsync(bool pedida)
    {
        var atual = _fonte.VersaoEmUso();
        if (atual.Length == 0) return "Este é um build local (sem versão): não se atualiza.";
        if (!pedida && !AvisarAtualizacao) return "";
        if (_instalada is { } feita) return $"A {feita} já está instalada; vale quando o LTail reabrir.";
        if (_baixando) return "A versão nova está sendo baixada.";
        try
        {
            var agora = DateTimeOffset.UtcNow;
            // uma data no futuro (o relógio foi acertado) não segura a consulta
            var recente = _config.UltimaChecagem is { } quando && quando <= agora && agora - quando < Atualizador.IntervaloDeChecagem;
            var tag = _config.UltimaTagVista ?? "";
            if (pedida || !recente || _disponivel is null && Atualizador.TemNovidade(atual, tag))
            {
                var release = await _fonte.Consultar();
                tag = release?.Tag ?? "";
                _disponivel = release is not null && Atualizador.TemNovidade(atual, tag) ? release : null;
                (_config.UltimaChecagem, _config.UltimaTagVista) = (agora, tag);
                _config.Gravar();
                PorPilula();
            }
            return _disponivel is { } r ? $"A versão {r.Tag} está disponível (em uso: {atual})."
                : tag.Length == 0 ? "Ainda não há versão publicada."
                : $"Você está na versão mais nova ({atual}).";
        }
        catch (Exception e)
        {
            return pedida ? "Não foi possível procurar: " + e.Message : "";
        }
    }

    /// <summary>O clique na pílula: instala o que está disponível, ou reinicia no que já foi instalado.</summary>
    [RelayCommand]
    private async Task AgirNaAtualizacaoAsync()
    {
        if (_baixando) return;
        if (_instalada is not null) await ReiniciarAsync();
        else if (_disponivel is { } release) await InstalarAsync(release);
    }

    private async Task InstalarAsync(Release release)
    {
        var exe = _fonte.Executavel();
        if (release.Executavel is not { } arquivo || exe is null || !_fonte.PodeTrocar())
        {
            // build de pasta, pasta sem gravação ou release sem executável deste sistema: a página resolve
            _ambiente.Abrir(release.Url);
            return;
        }
        var tamanho = arquivo.Tamanho > 0 ? $" ({arquivo.Tamanho / 1024d / 1024d:N0} MB)" : "";
        if (!await PerguntarAsync(new Dialogo
            {
                Titulo = $"Instalar o LTail {release.Tag}?",
                Mensagem = $"Baixa o executável{tamanho} e troca o atual. A versão nova vale quando o LTail abrir de novo. O Tailscale não é afetado.",
                Ok = "Instalar",
            })) return;

        _baixando = true;
        Pilula = "Baixando…";
        try
        {
            // o último aviso do Progress pode chegar depois do fim: sem a marca, a pílula ficava em "100%"
            var progresso = new Progress<double>(p =>
            {
                if (_baixando) Pilula = $"Baixando… {(int)(p * 100)}%";
            });
            var baixado = await _fonte.Baixar(arquivo, Path.GetDirectoryName(exe)!, progresso);
            Atualizador.Trocar(exe, baixado);
            (_instalada, _disponivel) = (release.Tag, null);
            TextoDaAtualizacao = "";
        }
        catch (Exception e)
        {
            Avisar("A atualização não foi instalada: " + e.Message, erro: true);
        }
        finally
        {
            _baixando = false;
            PorPilula();
        }
    }

    private async Task ReiniciarAsync()
    {
        // só há o que perder com um envio ou um login no meio
        if ((Enviando || Entrando) && !await PerguntarAsync(new Dialogo
            {
                Titulo = $"Reiniciar na versão {_instalada}?",
                Mensagem = Enviando ? "O envio de arquivos em andamento será interrompido." : "O login em andamento será interrompido.",
                Ok = "Reiniciar",
                Perigo = true,
            })) return;
        CancelarEnvio();
        CancelarLogin();
        try { _ambiente.Reiniciar(_fonte.Executavel()!); }
        catch (Exception e) { Avisar("Não foi possível reabrir: " + e.Message, erro: true); }
    }
}
