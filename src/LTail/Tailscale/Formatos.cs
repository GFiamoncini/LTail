using System.Globalization;
using System.Text.RegularExpressions;

namespace LTail.Tailscale;

/// <summary>Os textos da tela a partir do que o tailscale diz.</summary>
public static partial class Formatos
{
    public static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    public static string Tamanho(long bytes)
    {
        string[] unidades = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var i = 0;
        for (; v >= 1024 && i < unidades.Length - 1; i++) v /= 1024;
        return v.ToString(i == 0 ? "0" : "0.#", Brasil) + " " + unidades[i];
    }

    /// <summary>"há 8 dias"; vazio para a data zero do Go (nunca visto, ou está online).</summary>
    public static string Ha(DateTimeOffset quando, DateTimeOffset agora)
    {
        if (quando.Year < 2000) return "";
        var t = agora - quando;
        static string N(int n, string um, string varios) => $"há {n} {(n == 1 ? um : varios)}";
        if (t.TotalMinutes < 1) return "agora há pouco";
        if (t.TotalHours < 1) return N((int)t.TotalMinutes, "minuto", "minutos");
        if (t.TotalDays < 1) return N((int)t.TotalHours, "hora", "horas");
        if (t.TotalDays < 60) return N((int)t.TotalDays, "dia", "dias");
        return "em " + quando.ToLocalTime().ToString("dd/MM/yyyy", Brasil);
    }

    public static string Sistema(string? os) => os?.ToLowerInvariant() switch
    {
        "linux" => "Linux",
        "windows" => "Windows",
        "macos" => "macOS",
        "ios" => "iOS",
        "android" => "Android",
        "tvos" => "tvOS",
        null or "" => "",
        _ => os!,
    };

    /// <summary>A resposta do "tailscale ping": a última, que é a do caminho que ficou.</summary>
    public static string? Ping(string saida)
    {
        if (Pongs().Matches(saida) is not { Count: > 0 } pongs) return null;
        var ultimo = pongs[^1];
        var via = ultimo.Groups["via"].Value;
        var caminho = Derp().Match(via) is { Success: true } derp ? $"pelo relay {derp.Groups[1].Value}" : $"direto, {via}";
        return $"{ultimo.Groups["tempo"].Value.Replace("ms", " ms")} · {caminho}";
    }

    [GeneratedRegex(@"^pong from .* via (?<via>\S+) in (?<tempo>\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex Pongs();

    [GeneratedRegex(@"^DERP\((.+)\)$")]
    private static partial Regex Derp();

    /// <summary>Um nome de usuário do Linux: vai para a linha do ssh, onde um "-" na frente seria uma opção.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.\-\\@]*$")]
    public static partial Regex UsuarioDeSsh();
}
