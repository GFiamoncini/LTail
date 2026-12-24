using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LTail.Controls;
using LTail.Tailscale;
using LTail.ViewModels;
using LTail.Views;
using Xunit;

namespace LTail.Testes;

public class JanelaTests
{
    private readonly ServicoFalso _s = new() { Responder = l => l.StartsWith("netcheck") ? new Resultado(0, Exemplos.Netcheck, "") : null };

    private async Task<MainWindow> Abrir(double largura = 940, double altura = 640)
    {
        var j = new MainWindow(_s, new Config { Largura = largura, Altura = altura }, new AmbienteFalso());
        j.Show();
        await j.Vm.AtualizarAsync();
        Dispatcher.UIThread.RunJobs();
        return j;
    }

    /// <summary>Com LTAIL_FOTOS=pasta, grava a tela para conferir o visual.</summary>
    private static void Foto(Window j, string nome)
    {
        Dispatcher.UIThread.RunJobs();
        if (Environment.GetEnvironmentVariable("LTAIL_FOTOS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        j.CaptureRenderedFrame()!.Save(Path.Combine(pasta, nome + ".png"));
    }

    [AvaloniaFact]
    public async Task Todas_as_telas_abrem_nos_dois_temas_e_no_tamanho_minimo()
    {
        _s.Arquivos = """[{"Name":"foto das férias.jpg","Size":3145728}]""";
        _s.Contas = """[{"id":"a1","tailnet":"pessoa@exemplo.com","account":"pessoa@exemplo.com","selected":true},{"id":"b2","tailnet":"trabalho.com","account":"pessoa@trabalho.com","selected":false}]""";
        foreach (var (tema, sufixo, l, a) in new[] { (ThemeVariant.Dark, "", 940, 640), (ThemeVariant.Light, "-claro", 940, 640), (ThemeVariant.Dark, "-minimo", 760, 460) })
        {
            Application.Current!.RequestedThemeVariant = tema;
            var j = await Abrir(l, a);
            for (var i = 0; i < j.Vm.Secoes.Count; i++)
            {
                j.Vm.Secao = i;
                await j.Vm.AoEntrarNaSecaoAsync();
                Dispatcher.UIThread.RunJobs();
                Assert.Single(j.GetVisualDescendants().OfType<UserControl>(), u => u.IsVisible && u.Parent is Panel && u is not LinhaDePreferencia);
                Assert.All(j.GetVisualDescendants().OfType<ScrollViewer>(), r => Assert.Equal(0, r.Offset.Y));
                Foto(j, $"{i}-{j.Vm.Secoes[i].Nome}{sufixo}");
            }
            j.Close();
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
    }

    [AvaloniaFact]
    public async Task Interruptor_clicado_roda_o_comando()
    {
        var j = await Abrir();
        j.Vm.Secao = JanelaViewModel.SecaoPreferencias;
        Dispatcher.UIThread.RunJobs();
        var chave = j.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.DataContext is PreferenciaVm { Opcao: "shields-up" });
        var p = chave.TranslatePoint(new Point(chave.Bounds.Width / 2, chave.Bounds.Height / 2), j)!.Value;
        j.MouseDown(p, MouseButton.Left);
        j.MouseUp(p, MouseButton.Left);
        await ((PreferenciaVm)chave.DataContext!).Mudanca;
        Assert.True(_s.Escudo);
        Assert.True(chave.IsChecked);
        j.Close();
    }

    [AvaloniaFact]
    public async Task Pergunta_recebe_o_foco_e_o_teclado_responde()
    {
        var j = await Abrir();
        var t = j.Vm.SairDaContaCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Foto(j, "pergunta");
        Assert.Equal("OkDaPergunta", (j.FocusManager!.GetFocusedElement() as Control)?.Name);
        j.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await t;
        Assert.DoesNotContain("logout", _s.Comandos);

        var pi = j.Vm.Dispositivos.Single(d => d.Id == "pi");
        t = pi.SshCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Foto(j, "pergunta-ssh");
        Assert.IsType<TextBox>(j.FocusManager.GetFocusedElement());
        j.KeyTextInput("admin");
        j.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await t;
        Assert.False(j.Vm.TemPergunta);
        j.Close();
    }

    [AvaloniaFact]
    public async Task Pilula_da_atualizacao_aparece_na_lateral()
    {
        var fonte = new FonteDeAtualizacao { VersaoEmUso = () => "1.0.0.1", Consultar = () => Task.FromResult<Servicos.Release?>(new("1.0.0.2", "", "", [])) };
        var j = new MainWindow(_s, new Config { Altura = 860 }, new AmbienteFalso(), fonte);
        j.Show();
        await j.Vm.AtualizarAsync();
        Assert.False(j.FindControl<Button>("Pilula")!.IsVisible);
        j.Vm.Secao = JanelaViewModel.SecaoPreferencias;
        await j.Vm.ProcurarAtualizacaoCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(j.FindControl<Button>("Pilula")!.IsVisible);
        Foto(j, "atualizacao");
        j.Close();
    }

    [AvaloniaFact]
    public async Task Menu_do_dispositivo_abre_com_as_acoes()
    {
        var j = await Abrir();
        var botao = j.GetVisualDescendants().OfType<Button>().First(b => b.Flyout is not null && b.DataContext is DispositivoVm { Id: "pi" });
        botao.Flyout!.ShowAt(botao);
        Dispatcher.UIThread.RunJobs();
        Foto(j, "menu");
        var itens = ((MenuFlyout)botao.Flyout).Items.OfType<MenuItem>().ToList();
        Assert.All(itens, i => Assert.NotNull(i.Command));
        Assert.True(itens[0].IsVisible);
        j.Close();
    }

    [AvaloniaFact]
    public async Task Situacoes_sem_conexao_e_sem_permissao()
    {
        _s.Operador = false;
        var j = await Abrir();
        Assert.True(j.FindControl<Border>("FaixaDaPermissao")!.IsVisible);
        j.Vm.Avisar("Um erro de exemplo.", erro: true);
        Foto(j, "sem-permissao");
        _s.Operador = true;
        foreach (var (estado, botao) in new[] { ("Stopped", "Conectar"), ("NeedsLogin", "Entrar"), ("Running", "Desconectar") })
        {
            _s.Estado = estado;
            await j.Vm.AtualizarAsync();
            Foto(j, "estado-" + estado);
            Assert.Equal([botao], new[] { "Conectar", "Entrar", "Desconectar" }.Where(b => j.FindControl<Button>(b)!.IsVisible));
        }
        _s.Parado = true;
        await j.Vm.AtualizarAsync();
        Foto(j, "sem-servico");
        Assert.True(j.Vm.SemServico);
        j.Close();
    }

    [AvaloniaFact]
    public void GlifosTemDesenho()
    {
        var fonte = new Typeface("avares://LTail/Assets/Fontes#LTail Glifos").GlyphTypeface;
        Assert.Contains("LTail Glifos", fonte.FamilyName);
        foreach (var f in typeof(Glifos).GetFields(BindingFlags.Public | BindingFlags.Static))
            Assert.True(fonte.TryGetGlyph(((string)f.GetRawConstantValue()!)[0], out var g) && g != 0, f.Name);
    }
}
