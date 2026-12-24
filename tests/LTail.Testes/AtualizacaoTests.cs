using LTail.Servicos;
using LTail.ViewModels;
using Xunit;

namespace LTail.Testes;

public class AtualizadorTests
{
    [Theory]
    [InlineData("1.0.0.3+abc123", "1.0.0.3")]
    [InlineData("1.0.0.3-dev.5+abc123", "1.0.0.3-dev.5")]
    [InlineData("1.0.0+abc123", "")]       // build local: o padrão do .NET, três números
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SoAVersaoCarimbadaContaComoPublicada(string? informacional, string esperado) =>
        Assert.Equal(esperado, Atualizador.VersaoPublicada(informacional));

    [Theory]
    [InlineData("1.0.0.1", "1.0.0.2", true)]
    [InlineData("1.0.0.2", "1.0.0.2", false)]
    [InlineData("1.0.0.3", "1.0.0.2", false)]
    [InlineData("1.0.0.1-dev.5", "1.0.0.1", false)]   // compilado depois da 1.0.0.1
    [InlineData("1.0.0.1-dev.5", "1.0.0.2", true)]
    [InlineData("0.0.0.0-dev.3", "1.0.0.1", true)]    // antes da primeira tag
    [InlineData("1.0.0.1", "v1.0.0.2", true)]
    [InlineData("", "1.0.0.2", false)]                 // build local nunca
    [InlineData("1.0.0.1", "lixo", false)]
    public void ComparaSoOsNumeros(string atual, string tag, bool novidade) =>
        Assert.Equal(novidade, Atualizador.TemNovidade(atual, tag));

    [Theory]
    [InlineData("https://github.com/GFiamoncini/LTail/releases/tag/1.0.0.2", "1.0.0.2")]
    [InlineData("/GFiamoncini/LTail/releases/tag/1.0.0.2", "1.0.0.2")]       // relativo
    [InlineData("https://github.com/GFiamoncini/LTail/releases", null)]       // sem release nenhuma
    [InlineData("https://github.com/login?return_to=x", null)]
    public void AchaATagNoRedirecionamentoDaPaginaDaUltimaVersao(string endereco, string? tag) =>
        Assert.Equal(tag, Atualizador.TagDoEndereco(new Uri(endereco, UriKind.RelativeOrAbsolute)));

    [Fact]
    public void OExecutavelDaReleaseEODesteSistema()
    {
        var r = new Release("1.0.0.2", "", "",
        [
            new ArquivoDaRelease("LTail-1.0.0.2-linux-arm64", 1, "https://x/arm"),
            new ArquivoDaRelease("LTail-1.0.0.2" + Atualizador.SufixoDoExecutavel, 2, "https://x/este"),
        ]);
        Assert.Equal("https://x/este", r.Executavel?.Url);
    }

    [Fact]
    public void TrocaOExecutavelGuardandoOAntigoComPermissaoDeExecucao()
    {
        var pasta = Directory.CreateTempSubdirectory("ltail-troca-").FullName;
        try
        {
            var exe = Path.Combine(pasta, "LTail");
            File.WriteAllText(exe, "antigo");
            File.SetUnixFileMode(exe, (UnixFileMode)0b111_101_101);
            var novo = Path.Combine(pasta, ".LTail-1.0.0.2-linux-x64.baixando");
            File.WriteAllText(novo, "novo");
            File.SetUnixFileMode(novo, (UnixFileMode)0b110_100_100); // como vem do download: sem execução

            Atualizador.Trocar(exe, novo);
            Assert.Equal("novo", File.ReadAllText(exe));
            Assert.Equal("antigo", File.ReadAllText(exe + ".old"));
            Assert.True(File.GetUnixFileMode(exe).HasFlag(UnixFileMode.UserExecute));
            Assert.False(File.Exists(novo));

            // a próxima abertura apaga o antigo
            Atualizador.LimparAntigo(exe);
            Assert.False(File.Exists(exe + ".old"));

            // sem o arquivo novo, nada muda no lugar
            Assert.ThrowsAny<Exception>(() => Atualizador.Trocar(exe, Path.Combine(pasta, "nao-existe")));
            Assert.Equal("novo", File.ReadAllText(exe));
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void SoTrocaSozinhoOArquivoUnicoNumaPastaGravavel()
    {
        var pasta = Directory.CreateTempSubdirectory("ltail-pode-").FullName;
        try
        {
            var exe = Path.Combine(pasta, "LTail");
            Assert.True(Atualizador.PodeTrocarSozinho(exe, ""));
            Assert.False(Atualizador.PodeTrocarSozinho(exe, "/algum/lugar/LTail.dll")); // build de pasta
            Assert.False(Atualizador.PodeTrocarSozinho(null, ""));
            Assert.False(Atualizador.PodeTrocarSozinho("/proc/1/LTail", ""));          // sem gravação
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }
}

/// <summary>O fluxo no view model, com a rede e a reabertura de mentira e um executável numa pasta temporária.</summary>
public sealed class FluxoDaAtualizacaoTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("ltail-atualiza-").FullName;
    private readonly AmbienteFalso _a = new();
    private readonly ServicoFalso _s = new();
    private readonly Config _config = new();
    private string _versao = "1.0.0.1", _tag = "1.0.0.2";
    private int _consultas;
    private bool _pode = true, _semRede, _downloadFalha;
    private string Exe => Path.Combine(_pasta, "LTail");

    public FluxoDaAtualizacaoTests() => File.WriteAllText(Exe, "velho");
    public void Dispose() => Directory.Delete(_pasta, true);

    private JanelaViewModel Vm() => new(_s, _a, _config, new FonteDeAtualizacao
    {
        VersaoEmUso = () => _versao,
        Executavel = () => Exe,
        PodeTrocar = () => _pode,
        Consultar = () =>
        {
            _consultas++;
            if (_semRede) throw new HttpRequestException("sem rede");
            return Task.FromResult<Release?>(new Release(_tag, "https://pagina/" + _tag, "",
                [new ArquivoDaRelease("LTail-" + _tag + Atualizador.SufixoDoExecutavel, 4, "https://x/LTail")]));
        },
        Baixar = (_, pasta, p) =>
        {
            if (_downloadFalha) throw new InvalidOperationException("veio incompleto");
            var destino = Path.Combine(pasta, ".baixando");
            File.WriteAllText(destino, "novo");
            p.Report(1);
            return Task.FromResult(destino);
        },
    });

    private static async Task Responder(JanelaViewModel vm, Task acao, bool sim)
    {
        for (var i = 0; i < 300 && !vm.TemPergunta; i++) await Task.Delay(10);
        (sim ? vm.Pergunta!.ConfirmarCommand : vm.Pergunta!.CancelarCommand).Execute(null);
        await acao;
    }

    [Fact]
    public async Task Avisa_instala_sem_reiniciar_e_reinicia_a_pedido()
    {
        var vm = Vm();
        await vm.VerificarAtualizacaoAsync(pedida: false);
        Assert.Equal("Atualização 1.0.0.2", vm.Pilula);
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: false);
        Assert.Equal("velho", File.ReadAllText(Exe));
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: true);
        await Task.Delay(50); // o último aviso do Progress, atrasado, não pode mexer na pílula
        Assert.Equal("novo", File.ReadAllText(Exe));
        Assert.Equal("Reiniciar para a 1.0.0.2", vm.Pilula);
        Assert.Empty(_a.Reinicios);
        await vm.AgirNaAtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal([Exe], _a.Reinicios);
    }

    [Fact]
    public async Task Com_envio_em_andamento_pergunta_antes_de_reiniciar()
    {
        var vm = Vm();
        await vm.ConsultarAsync();
        await vm.VerificarAtualizacaoAsync(pedida: false);
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: true);
        _a.Arquivos = ["/tmp/a"];
        _s.Pendente = new();
        var envio = vm.Destinos[0].EnviarCommand.ExecuteAsync(null);
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: false);
        Assert.Empty(_a.Reinicios);
        Assert.True(vm.Enviando);
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: true);
        await envio;
        Assert.Single(_a.Reinicios);
    }

    [Fact]
    public async Task Consulta_uma_vez_por_dia_e_respeita_o_desligado()
    {
        _tag = "1.0.0.1";
        Assert.Contains("mais nova", await Vm().VerificarAtualizacaoAsync(pedida: false));
        await Vm().VerificarAtualizacaoAsync(pedida: false); // reaberto no mesmo dia: vale a de há pouco
        Assert.Equal(1, _consultas);
        await Vm().VerificarAtualizacaoAsync(pedida: true);
        Assert.Equal(2, _consultas);
        _config.UltimaChecagem = DateTimeOffset.UtcNow.AddHours(-25);
        await Vm().VerificarAtualizacaoAsync(pedida: false);
        Assert.Equal(3, _consultas);
        var vm = Vm();
        vm.AvisarAtualizacao = false;
        _config.UltimaChecagem = null;
        await vm.VerificarAtualizacaoAsync(pedida: false);
        Assert.Equal(3, _consultas);
    }

    [Fact]
    public async Task Novidade_vista_volta_a_aparecer_ao_reabrir()
    {
        await Vm().VerificarAtualizacaoAsync(pedida: false);
        var vm = Vm();
        await vm.VerificarAtualizacaoAsync(pedida: false);
        Assert.Equal("Atualização 1.0.0.2", vm.Pilula);
    }

    [Fact]
    public async Task Falhas_nao_estragam_nada()
    {
        _semRede = true;
        var vm = Vm();
        Assert.Equal("", await vm.VerificarAtualizacaoAsync(pedida: false));
        Assert.Contains("sem rede", await vm.VerificarAtualizacaoAsync(pedida: true));
        Assert.Null(vm.Pilula);

        (_semRede, _downloadFalha) = (false, true);
        await vm.VerificarAtualizacaoAsync(pedida: true);
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: true);
        Assert.True(vm.AvisoDeErro);
        Assert.Equal("velho", File.ReadAllText(Exe));
        Assert.Equal("Atualização 1.0.0.2", vm.Pilula); // dá para tentar de novo
    }

    [Fact]
    public async Task Sem_poder_trocar_abre_a_pagina_e_build_local_nao_procura()
    {
        _pode = false;
        var vm = Vm();
        await vm.VerificarAtualizacaoAsync(pedida: true);
        await vm.AgirNaAtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal(["https://pagina/1.0.0.2"], _a.Abertos);
        _versao = "";
        Assert.Contains("build local", await Vm().VerificarAtualizacaoAsync(pedida: true));
        Assert.Equal(1, _consultas);
    }

    /// <summary>
    /// A release de verdade: com LTAIL_REDE_DE_TESTE=1, acha a última no GitHub, baixa, troca numa pasta temporária
    /// e pergunta a versão ao executável que ficou.
    /// </summary>
    [Fact]
    public async Task Atualiza_pela_release_de_verdade()
    {
        if (Environment.GetEnvironmentVariable("LTAIL_REDE_DE_TESTE") != "1") return;
        File.SetUnixFileMode(Exe, (UnixFileMode)0b111_101_101);
        var vm = new JanelaViewModel(_s, _a, _config, new FonteDeAtualizacao { VersaoEmUso = () => "1.0.0.0", Executavel = () => Exe, PodeTrocar = () => true });
        await vm.VerificarAtualizacaoAsync(pedida: true);
        Assert.StartsWith("Atualização 1.0.0.", vm.Pilula);
        var tag = vm.Pilula!.Split(' ')[1];
        await Responder(vm, vm.AgirNaAtualizacaoCommand.ExecuteAsync(null), sim: true);
        Assert.Equal("Reiniciar para a " + tag, vm.Pilula);
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Exe, "--version") { RedirectStandardOutput = true })!;
        Assert.Equal("LTail " + tag, (await p.StandardOutput.ReadToEndAsync()).Trim());
    }
}
