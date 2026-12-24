using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Controls;
using LTail.Servicos;
using LTail.Tailscale;

namespace LTail.ViewModels;

public enum Situacao { Lendo, SemServico, PrecisaEntrar, PrecisaAprovar, Desconectado, Conectando, Conectado }

public sealed record Secao(string Glifo, string Nome);

/// <summary>
/// A janela inteira: o estado do Tailscale, consultado a cada poucos segundos, e o que se pode fazer. Cada tela
/// tem a sua parte num arquivo (.Dispositivos, .Saida, .Arquivos, .Preferencias, .Diagnostico, .Conta);
/// .Atualizacao é a do próprio LTail.
/// </summary>
public sealed partial class JanelaViewModel : ObservableObject
{
    private static readonly TimeSpan PrazoComum = TimeSpan.FromSeconds(40);
    private readonly IServico _servico;
    private readonly IAmbiente _ambiente;
    private readonly Config _config;
    private readonly SemaphoreSlim _consulta = new(1, 1);
    // muda a cada comando: a consulta que começou antes dele traz o estado velho e é jogada fora
    private int _geracao;

    public JanelaViewModel(IServico servico, IAmbiente ambiente, Config config, FonteDeAtualizacao? fonte = null)
    {
        _fonte = fonte ?? new FonteDeAtualizacao();
        _avisarAtualizacao = config.AvisarAtualizacao;
        _servico = servico;
        _ambiente = ambiente;
        _config = config;
        Este = new DispositivoVm(this, "");
        MontarPreferencias();
        _pastaDeRecebidos = PastaInicial();
        _tema = Math.Max(0, Array.IndexOf(Temas, config.Tema));
    }

    public IReadOnlyList<Secao> Secoes { get; } =
    [
        new(Glifos.Dispositivos, "Dispositivos"),
        new(Glifos.Saida, "Nó de saída"),
        new(Glifos.Arquivos, "Arquivos"),
        new(Glifos.Diagnostico, "Diagnóstico"),
        new(Glifos.Preferencias, "Preferências"),
        new(Glifos.Conta, "Conta"),
    ];

    public const int SecaoDispositivos = 0, SecaoSaida = 1, SecaoArquivos = 2, SecaoDiagnostico = 3, SecaoPreferencias = 4, SecaoConta = 5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NosDispositivos), nameof(NaSaida), nameof(NosArquivos),
        nameof(NoDiagnostico), nameof(NasPreferencias), nameof(NaConta))]
    private int _secao;

    public bool NosDispositivos => Secao == SecaoDispositivos;
    public bool NaSaida => Secao == SecaoSaida;
    public bool NosArquivos => Secao == SecaoArquivos;
    public bool NoDiagnostico => Secao == SecaoDiagnostico;
    public bool NasPreferencias => Secao == SecaoPreferencias;
    public bool NaConta => Secao == SecaoConta;

    partial void OnSecaoChanged(int value) => _ = AoEntrarNaSecaoAsync();

    /// <summary>O que só se busca quando a tela aparece: a caixa de entrada, o diagnóstico, as contas.</summary>
    internal async Task AoEntrarNaSecaoAsync()
    {
        if (NosArquivos) await LerRecebidosAsync();
        else if (NoDiagnostico && Regioes.Count == 0 && !Diagnosticando) await DiagnosticarAsync();
        else if (NaConta) await LerContasAsync();
    }

    // ---- o estado

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDaSituacao), nameof(Conectado), nameof(EmEspera), nameof(ComErro),
        nameof(PodeConectar), nameof(PodeDesconectar), nameof(PodeEntrar), nameof(SemServico), nameof(TemServico),
        nameof(AvisoDaSituacao), nameof(TemAvisoDaSituacao))]
    private Situacao _situacao = Situacao.Lendo;

    public bool Conectado => Situacao == Situacao.Conectado;
    public bool EmEspera => Situacao is Situacao.Conectando or Situacao.PrecisaAprovar or Situacao.PrecisaEntrar;
    public bool ComErro => SemServico;
    public bool SemServico => Situacao == Situacao.SemServico;
    public bool TemServico => !SemServico;
    public bool PodeConectar => Situacao == Situacao.Desconectado;
    public bool PodeDesconectar => Situacao is Situacao.Conectado or Situacao.Conectando;
    public bool PodeEntrar => Situacao == Situacao.PrecisaEntrar;

    public string TextoDaSituacao => Situacao switch
    {
        Situacao.Lendo => "Lendo…",
        Situacao.SemServico => "Serviço parado",
        Situacao.PrecisaEntrar => "Sem conta",
        Situacao.PrecisaAprovar => "Esperando aprovação",
        Situacao.Desconectado => "Desconectado",
        Situacao.Conectando => "Conectando…",
        _ => "Conectado",
    };

    public string AvisoDaSituacao => Situacao switch
    {
        Situacao.SemServico => "O serviço do Tailscale (tailscaled) não está respondendo. Sem ele nada aqui funciona.",
        Situacao.PrecisaEntrar => "Este computador não está em nenhuma conta do Tailscale. Entre pelo navegador para colocá-lo na sua rede.",
        Situacao.PrecisaAprovar => "Um administrador da rede precisa aprovar este computador no painel do Tailscale.",
        Situacao.Desconectado => "O Tailscale está desligado neste computador: os outros dispositivos não o alcançam, nem ele a eles.",
        _ => "",
    };
    public bool TemAvisoDaSituacao => AvisoDaSituacao.Length > 0;

    [ObservableProperty] private string _nomeDaRede = "";
    [ObservableProperty] private string _versaoDoTailscale = "";
    [ObservableProperty] private bool _semPermissao;
    [ObservableProperty] private string? _enderecoDeLogin;

    public static string VersaoDoLTail { get; } =
        "LTail " + (Atualizador.VersaoEmUso is { Length: > 0 } v ? v : "(build local)");

    /// <summary>A consulta do relógio: se já há uma em andamento, esta não faz falta.</summary>
    public async Task ConsultarAsync()
    {
        if (!await _consulta.WaitAsync(0)) return;
        try { await LerEstadoAsync(); }
        finally { _consulta.Release(); }
    }

    /// <summary>A consulta depois de um comando: espera a que estiver em andamento e lê de novo.</summary>
    [RelayCommand]
    public async Task AtualizarAsync()
    {
        await _consulta.WaitAsync();
        try { await LerEstadoAsync(); }
        finally { _consulta.Release(); }
    }

    private async Task LerEstadoAsync()
    {
        var geracao = _geracao;
        var lendoStatus = _servico.ObterAsync("status");
        var lendoPrefs = _servico.ObterAsync("prefs");
        var respostaDoStatus = await lendoStatus;
        var respostaDasPrefs = await lendoPrefs;
        if (geracao != _geracao) return;

        var status = respostaDoStatus is { Codigo: 200 } s ? Json.Ler<Status>(s.Corpo) : null;
        if (status is null)
        {
            Situacao = Situacao.SemServico;
            NomeDaRede = "";
            EnderecoDeLogin = null;
            PorDispositivos(new Status());
            return;
        }

        Situacao = status.BackendState switch
        {
            "Running" => Situacao.Conectado,
            "Stopped" => Situacao.Desconectado,
            "NeedsLogin" => Situacao.PrecisaEntrar,
            "NeedsMachineAuth" => Situacao.PrecisaAprovar,
            _ => Situacao.Conectando,
        };
        VersaoDoTailscale = "Tailscale " + (status.Version ?? "").Split('-')[0];
        NomeDaRede = status.CurrentTailnet?.Name ?? "";
        EnderecoDeLogin = string.IsNullOrEmpty(status.AuthURL) ? null : status.AuthURL;
        if (!PodeEntrar) _loginAberto = null;
        PorDispositivos(status);
        PorConta(status);
        PorAvisosDeSaude(status);

        if (respostaDasPrefs is { Codigo: 200 } p && Json.Ler<Prefs>(p.Corpo) is { } prefs)
        {
            SemPermissao = prefs.OperatorUser != Servico.UsuarioAtual && Servico.UsuarioAtual != "root";
            PorPreferencias(prefs);
        }
    }

    // ---- mudar

    /// <summary>
    /// Roda um comando que muda algo e lê o estado de novo. Sem permissão, oferece a autorização e tenta outra
    /// vez. O erro vai para o aviso do rodapé.
    /// </summary>
    /// <param name="feito">O aviso quando dá certo; null não avisa (a tela já mostra).</param>
    public Task<bool> MudarAsync(string? feito, params string[] args) => MudarAsync(feito, PrazoComum, default, args);

    private async Task<bool> MudarAsync(string? feito, TimeSpan prazo, CancellationToken parar, string[] args)
    {
        _geracao++;
        var r = await _servico.RodarAsync(args, prazo, parar);
        if (r.SemPermissao)
        {
            if (!await AutorizarAsync()) return false;
            r = await _servico.RodarAsync(args, prazo, parar);
        }
        _geracao++;
        if (!r.Ok) Avisar(r.Mensagem, erro: !parar.IsCancellationRequested);
        // deu certo mas com ressalva (rota anunciada sem o encaminhamento de IP ligado, por exemplo)
        else if (r.Mensagem.Contains("warning", StringComparison.OrdinalIgnoreCase)) Avisar(r.Mensagem);
        else if (feito is not null) Avisar(feito);
        await AtualizarAsync();
        return r.Ok;
    }

    /// <summary>
    /// O "tailscale set --operator", uma vez só, com a senha pedida pelo sistema. Vale por conta do Tailscale:
    /// entrar em outra pode pedir de novo.
    /// </summary>
    [RelayCommand]
    public async Task<bool> AutorizarAsync()
    {
        var ok = await PerguntarAsync(new Dialogo
        {
            Titulo = "Autorizar seu usuário",
            Mensagem = $"O Tailscale só deixa o administrador mudar a conexão e as preferências. Autorizando “{Servico.UsuarioAtual}” "
                + "uma vez, o LTail (e o comando tailscale) passa a funcionar sem senha. O sistema vai pedir a senha de administrador agora.\n\n"
                + $"Comando: tailscale set --operator={Servico.UsuarioAtual}",
            Ok = "Autorizar",
        });
        if (!ok) return false;
        var r = await _servico.AutorizarAsync();
        // 126 é a janela da senha cancelada; 127, senha recusada ou sem o pkexec
        if (r.Ok) Avisar("Seu usuário está autorizado.");
        else if (r.Codigo == 126) Avisar("Autorização cancelada.");
        else Avisar(r.Mensagem, erro: true);
        await AtualizarAsync();
        return r.Ok;
    }

    [RelayCommand] private Task Conectar() => MudarAsync(null, "up");
    [RelayCommand] private Task Desconectar() => MudarAsync(null, "down");

    [RelayCommand]
    private async Task IniciarServico()
    {
        var r = await _servico.IniciarServicoAsync();
        if (!r.Ok) Avisar(r.Mensagem, erro: true);
        await AtualizarAsync();
    }

    // ---- avisos e perguntas

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemAviso))] private string _aviso = "";
    [ObservableProperty] private bool _avisoDeErro;
    public bool TemAviso => Aviso.Length > 0;
    private int _numeroDoAviso;

    public void Avisar(string texto, bool erro = false)
    {
        AvisoDeErro = erro;
        Aviso = texto.Trim();
        var numero = ++_numeroDoAviso;
        // o erro fica até ser fechado; o resto some sozinho
        if (!erro) _ = SumirAsync();
        async Task SumirAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(6));
            if (numero == _numeroDoAviso) Aviso = "";
        }
    }

    [RelayCommand] private void FecharAviso() => Aviso = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemPergunta))] private Dialogo? _pergunta;
    public bool TemPergunta => Pergunta is not null;

    private async Task<bool> PerguntarAsync(Dialogo d)
    {
        // uma por vez: a que estava aberta vale como cancelada
        Pergunta?.CancelarCommand.Execute(null);
        Pergunta = d;
        var ok = await d.Resposta;
        if (Pergunta == d) Pergunta = null;
        return ok;
    }

    public async Task CopiarAsync(string texto)
    {
        await _ambiente.CopiarAsync(texto);
        Avisar($"Copiado: {texto}");
    }
}
