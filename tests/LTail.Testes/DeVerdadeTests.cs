using LTail.Tailscale;
using LTail.ViewModels;
using Xunit;

namespace LTail.Testes;

/// <summary>
/// Contra um tailscaled de verdade, mas outro: LTAIL_SOCKET_DE_TESTE aponta para um isolado, sem conta (ver o
/// CLAUDE.md). Sem a variável não faz nada. Nunca aponte para o do sistema: estes testes mudam as preferências.
/// </summary>
public class DeVerdadeTests
{
    [Fact]
    public async Task Preferencias_e_login_no_tailscaled_isolado()
    {
        if (Environment.GetEnvironmentVariable("LTAIL_SOCKET_DE_TESTE") is not { Length: > 0 } socket) return;
        Assert.DoesNotContain("/run/tailscale", socket);
        var a = new AmbienteFalso();
        var vm = new JanelaViewModel(new Servico(socket), a, new Config());
        await vm.AtualizarAsync();
        Assert.Equal(Situacao.PrecisaEntrar, vm.Situacao);

        foreach (var p in vm.Preferencias.Where(p => p.Opcao != "auto-update").Append(vm.AcessoALan).Append(vm.OferecerSaida))
        {
            var antes = p.Ligada;
            p.Ligada = !antes;
            await p.Mudanca;
            await vm.AtualizarAsync();
            Assert.True(p.Ligada == !antes, $"{p.Opcao}: {vm.Aviso}");
            p.Ligada = antes;
            await p.Mudanca;
            await vm.AtualizarAsync();
            Assert.True(p.Ligada == antes, $"{p.Opcao}: {vm.Aviso}");
        }

        vm.Rotas = "10.9.0.0/24, 10.8.0.0/24";
        await vm.SalvarRotasCommand.ExecuteAsync(null);
        await vm.AtualizarAsync();
        Assert.Contains("10.9.0.0/24", vm.Rotas);
        vm.Rotas = "isto não é rota";
        await vm.SalvarRotasCommand.ExecuteAsync(null);
        Assert.True(vm.AvisoDeErro, vm.Aviso);
        vm.Rotas = "";
        await vm.SalvarRotasCommand.ExecuteAsync(null);
        vm.Hostname = "ltail-teste";
        await vm.SalvarHostnameCommand.ExecuteAsync(null);
        Assert.False(vm.SalvarHostnameCommand.CanExecute(null));

        var entrando = vm.EntrarCommand.ExecuteAsync(null);
        for (var i = 0; i < 100 && a.Abertos.Count == 0; i++) await Task.Delay(100);
        Assert.StartsWith("https://login.tailscale.com/", Assert.Single(a.Abertos));
        vm.CancelarLoginCommand.Execute(null);
        await entrando;
        Assert.False(vm.Entrando);
        Assert.Equal("ltail-teste", vm.Hostname);
    }

    [Fact]
    public async Task Sem_socket_e_servico_parado()
    {
        var vm = new JanelaViewModel(new Servico("/nao/existe.sock"), new AmbienteFalso(), new Config());
        await vm.ConsultarAsync();
        Assert.True(vm.SemServico);
    }
}
