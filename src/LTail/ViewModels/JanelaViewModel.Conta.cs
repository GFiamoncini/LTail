using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LTail.Tailscale;

namespace LTail.ViewModels;

public sealed record Conta(string Id, string Nome, string Rede, bool EmUso);

public sealed partial class JanelaViewModel
{
    private static readonly TimeSpan PrazoDoLogin = TimeSpan.FromMinutes(10);
    private CancellationTokenSource? _login;
    // o endereço que já foi para o navegador: a consulta o traz de novo a cada vez
    private string? _loginAberto;

    public ObservableCollection<Conta> Contas { get; } = [];

    [ObservableProperty] private string _nomeDoUsuario = "";
    [ObservableProperty] private string _loginDoUsuario = "";
    [ObservableProperty] private string _validadeDaChave = "";
    [ObservableProperty] private bool _temConta;
    [ObservableProperty] private bool _temOutrasContas;
    [ObservableProperty] private bool _entrando;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemAtualizacao))] private string _atualizacao = "";
    public bool TemAtualizacao => Atualizacao.Length > 0;

    private void PorConta(Status status)
    {
        var usuario = status.Self is { } eu ? status.User?.GetValueOrDefault(eu.UserID.ToString()) : null;
        TemConta = usuario is not null && !PodeEntrar;
        NomeDoUsuario = usuario?.DisplayName is { Length: > 0 } nome ? nome : usuario?.LoginName ?? "";
        LoginDoUsuario = usuario?.LoginName ?? "";
        ValidadeDaChave = status.Self?.KeyExpiry is { Year: > 2000 } ate
            ? $"A chave deste computador vale até {ate.ToLocalTime().ToString("dd/MM/yyyy", Formatos.Brasil)}; depois é preciso entrar de novo."
            : "A chave deste computador não expira.";
        Atualizacao = status.ClientVersion is { RunningLatest: false, LatestVersion: { Length: > 0 } nova }
            ? $"Há uma versão nova do Tailscale: {nova}." : "";
    }

    internal async Task LerContasAsync()
    {
        // sem permissão a lista não vem; a conta em uso aparece do mesmo jeito, pelo status
        var r = await _servico.RodarAsync(["switch", "--list", "--json"], TimeSpan.FromSeconds(10));
        var perfis = r.Ok ? Json.Ler<List<Perfil>>(r.Saida) ?? [] : [];
        Igualar(Contas, perfis.Where(p => p.Id.Length > 0).Select(p => new Conta(p.Id,
            p.Nickname is { Length: > 0 } apelido ? apelido : p.Account ?? p.Id, p.Tailnet ?? "", p.Selected)));
        TemOutrasContas = Contas.Count > 1;
    }

    /// <summary>
    /// Entra na conta (ou de novo nela, com a chave vencida): o navegador abre na página do Tailscale. É pela
    /// LocalAPI, como os apps oficiais: o "tailscale up" se recusa a entrar com alguma preferência fora do padrão
    /// (o nome do computador, por exemplo) sem repetir todas na linha.
    /// </summary>
    [RelayCommand]
    private Task Entrar() => AcompanharLoginAsync(async parar =>
    {
        const string ligar = """{"WantRunning":true,"WantRunningSet":true}""";
        var r = await _servico.EnviarAsync(HttpMethod.Patch, "prefs", ligar);
        if (r is { Codigo: 403 })
        {
            if (!await AutorizarAsync()) return false;
            r = await _servico.EnviarAsync(HttpMethod.Patch, "prefs", ligar);
        }
        if (r is { Codigo: 200 }) r = await _servico.EnviarAsync(HttpMethod.Post, "login-interactive");
        if (r is not { Codigo: >= 200 and < 300 })
        {
            Avisar(r is { Corpo: { Length: > 0 } erro } ? erro : "Não consegui começar o login.", erro: true);
            return false;
        }
        // daqui em diante é com a pessoa, no navegador
        while (!parar.IsCancellationRequested)
        {
            if (Situacao is Situacao.Conectado or Situacao.PrecisaAprovar) return true;
            await Task.WhenAny(Task.Delay(EsperaDoLogin, parar));
        }
        return false;
    });

    [RelayCommand]
    private async Task AdicionarContaAsync()
    {
        var ok = await PerguntarAsync(new Dialogo
        {
            Titulo = "Entrar em outra conta",
            Mensagem = "A conexão atual cai enquanto você entra na outra conta pelo navegador. A conta de agora continua guardada: dá para voltar a ela nesta tela.",
            Ok = "Continuar",
        });
        // o "operator" é de cada conta: sem ele, a nova já nasceria pedindo autorização. O comando só termina
        // quando a pessoa entra
        if (ok) await AcompanharLoginAsync(parar => MudarAsync(null, PrazoDoLogin, parar, ["login", $"--operator={Servico.UsuarioAtual}"]));
    }

    /// <summary>Enquanto o login não termina, consulta o estado e abre no navegador o endereço que aparecer nele.</summary>
    private async Task AcompanharLoginAsync(Func<CancellationToken, Task<bool>> login)
    {
        if (Entrando)
        {
            AbrirLogin();
            return;
        }
        Entrando = true;
        _loginAberto = null;
        using var parar = _login = new CancellationTokenSource(PrazoDoLogin);
        try
        {
            var entrando = login(parar.Token);
            while (!entrando.IsCompleted)
            {
                await Task.WhenAny(entrando, Task.Delay(EsperaDoLogin));
                if (entrando.IsCompleted) break;
                await AtualizarAsync();
                if (EnderecoDeLogin is { } endereco && endereco != _loginAberto) AbrirLogin();
            }
            if (await entrando) Avisar(Situacao == Situacao.PrecisaAprovar ? AvisoDaSituacao : "Este computador está na sua rede.");
        }
        finally
        {
            _login = null;
            Entrando = false;
        }
        await LerContasAsync();
    }

    internal TimeSpan EsperaDoLogin { get; set; } = TimeSpan.FromSeconds(1);

    [RelayCommand]
    private void AbrirLogin()
    {
        // só https: o endereço vem de fora e vai para o xdg-open
        if (EnderecoDeLogin is not { } endereco || !endereco.StartsWith("https://", StringComparison.Ordinal)) return;
        _loginAberto = endereco;
        _ambiente.Abrir(endereco);
    }

    [RelayCommand] private void CancelarLogin() => _login?.Cancel();

    [RelayCommand]
    private async Task TrocarContaAsync(Conta conta)
    {
        await MudarAsync($"Usando a conta {conta.Nome}.", "switch", conta.Id);
        await LerContasAsync();
    }

    [RelayCommand]
    private async Task SairDaContaAsync()
    {
        var ok = await PerguntarAsync(new Dialogo
        {
            Titulo = "Sair da conta",
            Mensagem = $"Este computador sai da rede de {LoginDoUsuario} e a chave dele é invalidada. Para voltar será preciso entrar de novo pelo navegador. "
                + "Para só parar por um tempo, use Desconectar.",
            Ok = "Sair da conta",
            Perigo = true,
        });
        if (!ok) return;
        await MudarAsync("Este computador saiu da conta.", "logout");
        await LerContasAsync();
    }
}
