using Avalonia;
using Avalonia.Controls;

namespace LTail.Controls;

/// <summary>O glifo e o texto de um botão: o StackPanel.comIcone do tema, sem repetir os dois TextBlock em cada um.</summary>
public sealed class ComIcone : StackPanel
{
    public static readonly StyledProperty<string?> GlifoProperty = AvaloniaProperty.Register<ComIcone, string?>(nameof(Glifo));
    public static readonly StyledProperty<string?> TextoProperty = AvaloniaProperty.Register<ComIcone, string?>(nameof(Texto));

    public ComIcone()
    {
        Classes.Add("comIcone");
        var glifo = new TextBlock { [!TextBlock.TextProperty] = this[!GlifoProperty] };
        glifo.Classes.Add("glifo");
        Children.Add(glifo);
        Children.Add(new TextBlock { [!TextBlock.TextProperty] = this[!TextoProperty] });
    }

    public string? Glifo { get => GetValue(GlifoProperty); set => SetValue(GlifoProperty, value); }
    public string? Texto { get => GetValue(TextoProperty); set => SetValue(TextoProperty, value); }

    // o seletor "StackPanel.comIcone" do tema não pega subclasse
    protected override Type StyleKeyOverride => typeof(StackPanel);
}
