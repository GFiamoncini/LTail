using LTail.Tailscale;
using LTail.ViewModels;
using Xunit;

namespace LTail.Testes;

public class VmTests
{
    private readonly ServicoFalso _s = new();
    private readonly AmbienteFalso _a = new();
    private readonly JanelaViewModel _vm;
    public VmTests() => _vm = new JanelaViewModel(_s, _a, new Config());

    private static async Task Ate(Func<bool> c)
    {
        for (var i = 0; i < 300 && !c(); i++) await Task.Delay(10);
        Assert.True(c());
    }

    [Fact]
    public async Task Le_o_estado_e_ordena_os_ligados_antes()
    {
        await _vm.ConsultarAsync();
        Assert.True(_vm.Conectado);
        Assert.False(_vm.SemPermissao);
        Assert.Equal(["celular", "servidor", "notebook"], _vm.Dispositivos.Select(d => d.Nome));
        var pi = _vm.Dispositivos[1];
        Assert.Equal("PI", pi.Apelido);
        Assert.Equal("Linux · conexão direta", pi.Detalhe);
        Assert.Equal("↓ 7 MB  ↑ 15 KB", pi.Trafego);
        Assert.Equal("Android · pelo relay sao", _vm.Dispositivos[0].Detalhe);
        Assert.Equal("Windows · visto há 8 dias", _vm.Dispositivos[2].Detalhe);
        Assert.Equal("Tailscale 1.106.6", _vm.VersaoDoTailscale);
        // a consulta seguinte mantém os mesmos objetos: o menu aberto num item não fecha
        await _vm.ConsultarAsync();
        Assert.Same(pi, _vm.Dispositivos[1]);
    }

    [Fact]
    public async Task Filtra_por_nome_ip_e_apelido()
    {
        await _vm.ConsultarAsync();
        _vm.Filtro = "pi";
        Assert.Contains(_vm.Dispositivos, d => d.Id == "pi");
        _vm.Filtro = "0.4";
        Assert.Equal(["celular"], _vm.Dispositivos.Select(d => d.Nome));
        _vm.Filtro = "nada disso";
        Assert.Empty(_vm.Dispositivos);
        Assert.Contains("filtro", _vm.SemDispositivos);
    }

    [Fact]
    public async Task Conecta_e_desconecta()
    {
        await _vm.ConsultarAsync();
        await _vm.DesconectarCommand.ExecuteAsync(null);
        Assert.True(_vm.PodeConectar);
        await _vm.ConectarCommand.ExecuteAsync(null);
        Assert.True(_vm.Conectado);
        Assert.Equal(["down", "up"], _s.Comandos);
    }

    [Fact]
    public async Task Sem_permissao_pede_autorizacao_e_tenta_de_novo()
    {
        _s.Operador = false;
        await _vm.ConsultarAsync();
        Assert.True(_vm.SemPermissao);
        var t = _vm.DesconectarCommand.ExecuteAsync(null);
        await Ate(() => _vm.TemPergunta);
        _vm.Pergunta!.ConfirmarCommand.Execute(null);
        await t;
        Assert.Equal(["down", "AUTORIZAR", "down"], _s.Comandos);
        Assert.True(_vm.PodeConectar);
        Assert.False(_vm.SemPermissao);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task Chave_volta_se_a_autorizacao_e_recusada(bool cancelaNaPergunta)
    {
        _s.Operador = _s.Autoriza = false;
        await _vm.ConsultarAsync();
        var escudo = _vm.Preferencias.Single(p => p.Opcao == "shields-up");
        escudo.Ligada = true;
        await Ate(() => _vm.TemPergunta);
        if (cancelaNaPergunta) _vm.Pergunta!.CancelarCommand.Execute(null);
        else _vm.Pergunta!.ConfirmarCommand.Execute(null);
        await escudo.Mudanca;
        Assert.False(escudo.Ligada);
        Assert.True(escudo.Livre);
        Assert.False(_s.Escudo);
    }

    [Fact]
    public async Task Consulta_que_comecou_antes_do_comando_nao_desfaz_a_chave()
    {
        await _vm.ConsultarAsync();
        var escudo = _vm.Preferencias.Single(p => p.Opcao == "shields-up");
        var trava = _s.Trava = new TaskCompletionSource();
        var velha = _vm.ConsultarAsync();
        escudo.Ligada = true;
        _s.Trava = null;
        trava.SetResult();
        await velha;
        await escudo.Mudanca;
        Assert.True(_s.Escudo);
        Assert.True(escudo.Ligada);
        Assert.Equal(["set --shields-up=true"], _s.Comandos);
    }

    [Fact]
    public async Task Erro_do_comando_aparece_e_a_chave_volta()
    {
        await _vm.ConsultarAsync();
        _s.Responder = l => l.StartsWith("set") ? new Resultado(1, "", "deu ruim") : null;
        var dns = _vm.Preferencias[0];
        dns.Ligada = false;
        await dns.Mudanca;
        Assert.True(dns.Ligada);
        Assert.Equal("deu ruim", _vm.Aviso);
        Assert.True(_vm.AvisoDeErro);
    }

    [Fact]
    public async Task No_de_saida_usa_e_para()
    {
        await _vm.ConsultarAsync();
        Assert.False(_vm.UsaSaida);
        await _vm.UsarSaidaCommand.ExecuteAsync(Assert.Single(_vm.NosDeSaida));
        Assert.Equal("servidor", _vm.SaidaEmUso);
        await _vm.SairDiretoCommand.ExecuteAsync(null);
        Assert.False(_vm.UsaSaida);
        Assert.Equal(["set --exit-node=100.64.0.3", "set --exit-node="], _s.Comandos);
    }

    [Fact]
    public async Task Rotas_e_nome_so_acompanham_a_consulta_sem_edicao()
    {
        _s.Rotas = """["0.0.0.0/0","::/0","10.0.0.0/24"]""";
        await _vm.ConsultarAsync();
        Assert.Equal("10.0.0.0/24", _vm.Rotas);
        Assert.True(_vm.OferecerSaida.Ligada);
        Assert.False(_vm.SalvarRotasCommand.CanExecute(null));
        _vm.Rotas = "10.0.0.0/24 192.168.1.0/24";
        await _vm.ConsultarAsync();
        Assert.Equal("10.0.0.0/24 192.168.1.0/24", _vm.Rotas);
        await _vm.SalvarRotasCommand.ExecuteAsync(null);
        Assert.Contains("set --advertise-routes=10.0.0.0/24,192.168.1.0/24", _s.Comandos);
        Assert.Equal("10.0.0.0/24, 192.168.1.0/24", _vm.Rotas);
        Assert.False(_vm.SalvarRotasCommand.CanExecute(null));

        _vm.Hostname = " novo ";
        await _vm.SalvarHostnameCommand.ExecuteAsync(null);
        Assert.Contains("set --hostname=novo", _s.Comandos);
        Assert.False(_vm.SalvarHostnameCommand.CanExecute(null));
    }

    [Fact]
    public async Task Envia_arquivos_e_recebe_sem_sobrescrever()
    {
        await _vm.ConsultarAsync();
        _a.Arquivos = ["/tmp/a b.txt"];
        var pi = _vm.Destinos.Single(d => d.Id == "pi");
        await pi.EnviarCommand.ExecuteAsync(null);
        Assert.Equal("file cp --update-interval=0 /tmp/a b.txt 100.64.0.3:", _s.Comandos[^1]);
        Assert.False(_vm.Enviando);
        Assert.False(_vm.Destinos.Single(d => d.Id == "win").EnviarCommand.CanExecute(null));

        Assert.False(_vm.ReceberCommand.CanExecute(null));
        _s.Arquivos = """[{"Name":"foto.jpg","Size":2048}]""";
        await _vm.LerRecebidosAsync();
        Assert.Equal(new Recebido("foto.jpg", "2 KB"), Assert.Single(_vm.Recebidos));
        await _vm.ReceberCommand.ExecuteAsync(null);
        Assert.Contains(_s.Comandos, c => c.StartsWith("file get --conflict=rename /"));
    }

    [Fact]
    public async Task Envio_cancelado_termina_sem_virar_erro()
    {
        await _vm.ConsultarAsync();
        _a.Arquivos = ["/tmp/a"];
        _s.Pendente = new();
        var t = _vm.Destinos[0].EnviarCommand.ExecuteAsync(null);
        await Ate(() => _vm.Enviando);
        _vm.CancelarEnvioCommand.Execute(null);
        await t;
        Assert.False(_vm.Enviando);
        Assert.False(_vm.AvisoDeErro);
    }

    [Fact]
    public async Task Ssh_lembra_o_usuario_e_recusa_nome_que_vira_opcao()
    {
        await _vm.ConsultarAsync();
        var pi = _vm.Dispositivos.Single(d => d.Id == "pi");
        var t = pi.SshCommand.ExecuteAsync(null);
        await Ate(() => _vm.TemPergunta);
        _vm.Pergunta!.Texto = "admin";
        _vm.Pergunta.ConfirmarCommand.Execute(null);
        await t;
        Assert.Equal("ssh admin@100.64.0.3", Assert.Single(_a.Terminais));

        t = pi.SshCommand.ExecuteAsync(null);
        await Ate(() => _vm.TemPergunta);
        Assert.Equal("admin", _vm.Pergunta!.Texto);
        _vm.Pergunta.Texto = "-oProxyCommand=x";
        _vm.Pergunta.ConfirmarCommand.Execute(null);
        await t;
        Assert.Single(_a.Terminais);
        Assert.True(_vm.AvisoDeErro);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task Login_abre_o_navegador_uma_vez_e_termina_conectado(bool operador)
    {
        (_s.Estado, _s.Operador) = ("NeedsLogin", operador);
        await _vm.ConsultarAsync();
        Assert.True(_vm.PodeEntrar);
        _vm.EsperaDoLogin = TimeSpan.FromMilliseconds(10);
        var t = _vm.EntrarCommand.ExecuteAsync(null);
        if (!operador)
        {
            await Ate(() => _vm.TemPergunta);
            _vm.Pergunta!.ConfirmarCommand.Execute(null);
        }
        await Ate(() => _a.Abertos.Count > 0);
        await Task.Delay(100);
        Assert.Equal(["https://login.tailscale.com/a/x"], _a.Abertos);
        (_s.Estado, _s.AuthURL) = ("Running", null);
        await t;
        Assert.True(_vm.Conectado);
        Assert.False(_vm.Entrando);
        // nunca pelo "up", que não aceita preferência fora do padrão
        Assert.DoesNotContain("up", _s.Comandos);
    }

    [Fact]
    public async Task Outra_conta_entra_pelo_comando_e_pode_ser_cancelada()
    {
        await _vm.ConsultarAsync();
        _s.Pendente = new();
        _vm.EsperaDoLogin = TimeSpan.FromMilliseconds(10);
        var t = _vm.AdicionarContaCommand.ExecuteAsync(null);
        await Ate(() => _vm.TemPergunta);
        _vm.Pergunta!.ConfirmarCommand.Execute(null);
        await Ate(() => _vm.Entrando);
        _vm.CancelarLoginCommand.Execute(null);
        await t;
        Assert.False(_vm.Entrando);
        Assert.False(_vm.AvisoDeErro);
        Assert.Contains($"login --operator={Environment.UserName}", _s.Comandos);
    }

    [Fact]
    public async Task Sair_da_conta_so_com_confirmacao()
    {
        await _vm.ConsultarAsync();
        var t = _vm.SairDaContaCommand.ExecuteAsync(null);
        await Ate(() => _vm.TemPergunta);
        Assert.True(_vm.Pergunta!.Perigo);
        _vm.Pergunta.CancelarCommand.Execute(null);
        await t;
        Assert.DoesNotContain("logout", _s.Comandos);
    }

    [Fact]
    public async Task Servico_parado_avisa_e_inicia()
    {
        _s.Parado = true;
        await _vm.ConsultarAsync();
        Assert.True(_vm.SemServico);
        await _vm.IniciarServicoCommand.ExecuteAsync(null);
        Assert.True(_vm.Conectado);
    }

    [Theory]
    [InlineData("pong from servidor (100.64.0.3) via 192.168.1.20:41641 in 8ms\n", "8 ms · direto, 192.168.1.20:41641")]
    [InlineData("pong from celular (100.64.0.4) via DERP(sao) in 31ms\npong from celular (100.64.0.4) via DERP(sao) in 20ms\ndirect connection not established\n", "20 ms · pelo relay sao")]
    [InlineData("ping \"100.64.0.2\" timed out\nno reply\n", null)]
    public void Le_o_ping(string saida, string? esperado) => Assert.Equal(esperado, Formatos.Ping(saida));

    [Fact]
    public async Task Diagnostico_mostra_as_regioes_pela_latencia()
    {
        _s.Responder = l => l.StartsWith("netcheck") ? new Resultado(0, Exemplos.Netcheck, "") : null;
        await _vm.DiagnosticarAsync();
        Assert.Equal(["São Paulo", "Miami", "New York City"], _vm.Regioes.Select(r => r.Nome));
        Assert.True(_vm.Regioes[0].Preferida);
        Assert.Equal("19,9 ms", _vm.Regioes[0].Latencia);
        Assert.Contains(_vm.Rede, i => i is { Nome: "Abertura de porta", Valor: "UPnP" });
    }

    [Fact]
    public void Config_vai_e_volta()
    {
        new Config { Tema = "claro", UsuariosDeSsh = { ["pi"] = "admin" } }.Gravar();
        var c = Config.Ler();
        Assert.Equal("claro", c.Tema);
        Assert.Equal("admin", c.UsuariosDeSsh["pi"]);
    }
}

internal static class Exemplos
{
    public const string Netcheck = """{"UDP":true,"IPv6":true,"IPv4":true,"MappingVariesByDestIP":false,"UPnP":true,"PMP":false,"PCP":false,"PreferredDERP":11,"RegionLatency":{"1":127356578,"10":120000813,"11":19876494}}""";
}
