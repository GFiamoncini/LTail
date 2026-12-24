using System.Text.Json;

namespace LTail.Tailscale;

// Só o que o LTail usa do JSON do tailscaled, com os nomes de lá: status (ipnstate.Status) e prefs (ipn.Prefs).

public sealed record Status
{
    public string? Version { get; init; }
    public string BackendState { get; init; } = "";
    public string? AuthURL { get; init; }
    public No? Self { get; init; }
    public List<string>? Health { get; init; }
    public Rede? CurrentTailnet { get; init; }
    public Dictionary<string, No>? Peer { get; init; }
    public Dictionary<string, Usuario>? User { get; init; }
    public VersaoDoCliente? ClientVersion { get; init; }
}

public sealed record Rede
{
    public string? Name { get; init; }
    public string? MagicDNSSuffix { get; init; }
    public bool MagicDNSEnabled { get; init; }
}

public sealed record VersaoDoCliente
{
    public bool RunningLatest { get; init; }
    public string? LatestVersion { get; init; }
}

public sealed record Usuario
{
    public string? LoginName { get; init; }
    public string? DisplayName { get; init; }
}

public sealed record No
{
    public string ID { get; init; } = "";
    public string? HostName { get; init; }
    public string? DNSName { get; init; }
    public string? OS { get; init; }
    public long UserID { get; init; }
    public List<string>? TailscaleIPs { get; init; }
    public string? CurAddr { get; init; }
    public string? Relay { get; init; }
    public long RxBytes { get; init; }
    public long TxBytes { get; init; }
    public DateTimeOffset LastSeen { get; init; }
    public bool Online { get; init; }
    public bool Active { get; init; }
    public bool ExitNode { get; init; }
    public bool ExitNodeOption { get; init; }
    /// <summary>1 é "pode receber arquivos"; os outros dizem por que não (desligado, sistema, de outro usuário).</summary>
    public int TaildropTarget { get; init; }
    public DateTimeOffset? KeyExpiry { get; init; }
}

public sealed record Prefs
{
    public bool RouteAll { get; init; }
    public bool ExitNodeAllowLANAccess { get; init; }
    public bool CorpDNS { get; init; }
    public bool RunSSH { get; init; }
    public bool ShieldsUp { get; init; }
    public string? Hostname { get; init; }
    public List<string>? AdvertiseRoutes { get; init; }
    public AtualizacaoAutomatica? AutoUpdate { get; init; }
    public string? OperatorUser { get; init; }

    // o nó de saída oferecido é, por dentro, a rota de tudo
    private static bool EhDeSaida(string rota) => rota is "0.0.0.0/0" or "::/0";
    public bool OfereceSaida => AdvertiseRoutes?.Any(EhDeSaida) == true;
    public string Rotas => string.Join(", ", (AdvertiseRoutes ?? []).Where(r => !EhDeSaida(r)));
}

public sealed record AtualizacaoAutomatica
{
    public bool Check { get; init; }
    public bool? Apply { get; init; }
}

public sealed record ArquivoRecebido
{
    public string Name { get; init; } = "";
    public long Size { get; init; }
}

/// <summary>Uma conta guardada, como no "tailscale switch --list --json".</summary>
public sealed record Perfil
{
    public string Id { get; init; } = "";
    public string? Nickname { get; init; }
    public string? Tailnet { get; init; }
    public string? Account { get; init; }
    public bool Selected { get; init; }
}

public sealed record Netcheck
{
    public bool UDP { get; init; }
    public bool IPv4 { get; init; }
    public bool IPv6 { get; init; }
    public bool? UPnP { get; init; }
    public bool? PMP { get; init; }
    public bool? PCP { get; init; }
    public bool? MappingVariesByDestIP { get; init; }
    public int PreferredDERP { get; init; }
    /// <summary>Latência por região, em nanossegundos.</summary>
    public Dictionary<string, long>? RegionLatency { get; init; }
}

public sealed record MapaDerp
{
    public Dictionary<string, RegiaoDerp>? Regions { get; init; }
}

public sealed record RegiaoDerp
{
    public string? RegionCode { get; init; }
    public string? RegionName { get; init; }
}

public static class Json
{
    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true };

    public static T? Ler<T>(string texto) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(texto, Opcoes); }
        catch (JsonException) { return null; }
    }
}
