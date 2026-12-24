using System.Text.Json;

namespace LTail;

/// <summary>O que o LTail lembra: ~/.config/LTail/config.json (LTAIL_HOME troca a pasta; os testes usam).</summary>
public sealed class Config
{
    /// <summary>"escuro", "claro" ou "sistema".</summary>
    public string Tema { get; set; } = "escuro";
    public double Largura { get; set; } = 940;
    public double Altura { get; set; } = 640;
    public string? PastaDeRecebidos { get; set; }
    /// <summary>O último usuário do SSH em cada dispositivo, pelo ID dele.</summary>
    public Dictionary<string, string> UsuariosDeSsh { get; set; } = [];

    /// <summary>Consultar uma vez por dia se saiu versão nova do LTail.</summary>
    public bool AvisarAtualizacao { get; set; } = true;
    /// <summary>A última consulta e a tag que ela deu.</summary>
    public DateTimeOffset? UltimaChecagem { get; set; }
    public string? UltimaTagVista { get; set; }

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static string Arquivo => Path.Combine(
        Environment.GetEnvironmentVariable("LTAIL_HOME") is { Length: > 0 } home ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LTail"),
        "config.json");

    public static Config Ler()
    {
        try
        {
            var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(Arquivo), Opcoes) ?? new Config();
            c.UsuariosDeSsh ??= [];
            return c;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Config();
        }
    }

    public void Gravar()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Arquivo)!);
            // ao lado e troca: uma queda no meio não deixa o arquivo pela metade
            var novo = Arquivo + ".novo";
            File.WriteAllText(novo, JsonSerializer.Serialize(this, Opcoes));
            File.Move(novo, Arquivo, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
