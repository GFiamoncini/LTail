using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LTail.Tailscale;
using LTail.ViewModels;

namespace LTail.Views;

public partial class MainWindow : Window
{
    private static readonly TimeSpan NaFrente = TimeSpan.FromSeconds(3), Atras = TimeSpan.FromSeconds(15);
    private readonly DispatcherTimer _relogio = new() { Interval = NaFrente };
    private readonly DispatcherTimer _atualizacao = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly Config _config;

    public JanelaViewModel Vm { get; }

    // o carregador do XAML quer um construtor sem parâmetros
    public MainWindow() : this(new Servico(), new Config()) { }

    public MainWindow(IServico servico, Config config, IAmbiente? ambiente = null, FonteDeAtualizacao? fonte = null)
    {
        _config = config;
        Vm = new JanelaViewModel(servico, ambiente ?? new Ambiente(this), config, fonte);
        DataContext = Vm;
        InitializeComponent();
        Width = Math.Max(MinWidth, config.Largura);
        Height = Math.Max(MinHeight, config.Altura);

        _relogio.Tick += async (_, _) =>
        {
            // minimizada, ninguém está olhando
            if (WindowState != WindowState.Minimized) await Vm.ConsultarAsync();
        };
        // a primeira logo depois de abrir; depois, de 3 em 3 horas (o Vm só vai à rede uma vez por dia)
        _atualizacao.Tick += async (_, _) =>
        {
            _atualizacao.Interval = TimeSpan.FromHours(3);
            await Vm.VerificarAtualizacaoAsync(pedida: false);
        };
        Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JanelaViewModel.Pergunta) && Vm.Pergunta is not null)
                Dispatcher.UIThread.Post(FocarPergunta, DispatcherPriority.Loaded);
        };
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _relogio.Start();
        _atualizacao.Start();
        await Vm.ConsultarAsync();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _relogio.Stop();
        _atualizacao.Stop();
        if (WindowState != WindowState.Normal) return;
        (_config.Largura, _config.Altura) = (Width, Height);
        _config.Gravar();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsActiveProperty || Vm is null) return;
        _relogio.Interval = IsActive ? NaFrente : Atras;
        // voltou para a frente: já com o estado de agora
        if (IsActive && _relogio.IsEnabled) _ = Vm.ConsultarAsync();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Vm.TemPergunta) return;
        if (e.Key == Key.F5)
        {
            _ = Vm.AtualizarAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            Vm.Secao = JanelaViewModel.SecaoDispositivos;
            Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "Filtro")?.Focus());
            e.Handled = true;
        }
    }

    private void FocarPergunta()
    {
        var alvos = ConteudoDaPergunta.GetVisualDescendants().OfType<InputElement>().ToList();
        if (alvos.OfType<TextBox>().FirstOrDefault(t => t.IsVisible) is { } campo)
        {
            campo.Focus();
            campo.SelectAll();
        }
        else alvos.FirstOrDefault(a => a.Name == "OkDaPergunta")?.Focus();
    }

    public void TrazerParaFrente()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
