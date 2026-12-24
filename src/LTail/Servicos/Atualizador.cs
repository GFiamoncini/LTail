using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LTail.Servicos;

/// <summary>Um arquivo anexado à release.</summary>
public sealed record ArquivoDaRelease(string Nome, long Tamanho, string Url);

/// <summary>A release do GitHub: a tag, a página, as notas e os arquivos.</summary>
public sealed record Release(string Tag, string Url, string Notas, IReadOnlyList<ArquivoDaRelease> Arquivos)
{
    /// <summary>O executável deste sistema (pelo fim do nome: "-linux-x64").</summary>
    public ArquivoDaRelease? Executavel => Arquivos.FirstOrDefault(a =>
        a.Nome.EndsWith(Atualizador.SufixoDoExecutavel, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// A atualização do próprio LTail pela release do GitHub, no esquema do LTerm (cópia: correção feita num vale para o outro): a versão vem da tag
/// (1.0.0.N), a consulta é à última release, e a troca é por renomeação (atual → .old, novo → atual).
/// No Linux o processo em execução segue no arquivo renomeado, então trocar não derruba nada: a versão
/// nova vale quando o LTail abrir de novo. Reiniciar fica a critério do usuário.
/// </summary>
public static class Atualizador
{
    public const string Slug = "GFiamoncini/LTail";

    public const string SufixoAntigo = ".old";

    public static readonly TimeSpan IntervaloDeChecagem = TimeSpan.FromHours(24);

    private static readonly TimeSpan PrazoDaConsulta = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PrazoDoDownload = TimeSpan.FromMinutes(10);

    /// <summary>Como termina, na release, o nome do executável deste sistema: LTail-1.0.0.N-linux-x64.</summary>
    public static string SufixoDoExecutavel =>
        "-linux-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>
    /// O executável em uso, guardado na abertura: depois da troca o /proc/self/exe passa a apontar para
    /// o ".old", e o caminho certo para reabrir é o de antes.
    /// </summary>
    public static string? Executavel { get; set; } = Environment.ProcessPath;

    /// <summary>Os testes fingem uma versão publicada.</summary>
    internal static string? VersaoForcada { get; set; }

    /// <summary>A versão em execução, quando carimbada (1.0.0.N ou 1.0.0.N-dev.M); vazia em build local.</summary>
    public static string VersaoEmUso => VersaoForcada ?? VersaoPublicada(
        typeof(Atualizador).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>A versão carimbada pelo workflow tem quatro números; a do build local ("1.0.0+abc") não.</summary>
    public static string VersaoPublicada(string? informacional)
    {
        if (string.IsNullOrWhiteSpace(informacional)) return "";
        var texto = informacional.Split('+')[0].Trim();
        return texto.Split('-')[0].Split('.').Length == 4 ? texto : "";
    }

    /// <summary>
    /// A release é mais nova que a versão em uso? Só os números contam: um "1.0.0.1-dev.5" foi compilado
    /// depois da 1.0.0.1, então não está atrás dela. Build local nunca tem novidade.
    /// </summary>
    public static bool TemNovidade(string versaoAtual, string tagDaRelease)
    {
        var atual = Numeros(versaoAtual);
        var nova = Numeros(tagDaRelease);
        return atual is not null && nova is not null && nova > atual;
    }

    private static Version? Numeros(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim().TrimStart('v', 'V').Split('+')[0].Split('-')[0];
        return limpo.Split('.').Length == 4 && Version.TryParse(limpo, out var v) ? v : null;
    }

    /// <summary>
    /// Dá para trocar sozinho: o executável é de arquivo único (o Location do assembly vem vazio; num
    /// build de pasta trocar só o executável desencontraria as DLLs) e a pasta aceita gravação.
    /// </summary>
    public static bool PodeTrocarSozinho(string? exe, string? localDoAssembly)
    {
        if (string.IsNullOrEmpty(exe) || !string.IsNullOrEmpty(localDoAssembly)) return false;
        var pasta = Path.GetDirectoryName(exe);
        return !string.IsNullOrEmpty(pasta) && Gravavel(pasta);
    }

    public static bool PodeTrocarSozinho() => PodeTrocarSozinho(Executavel, Assembly.GetEntryAssembly()?.Location);

    private static bool Gravavel(string pasta)
    {
        try
        {
            var teste = Path.Combine(pasta, ".ltail-" + Path.GetRandomFileName());
            using (File.Create(teste)) { }
            File.Delete(teste);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Apaga o executável antigo deixado pela troca anterior (na abertura; falhar aqui não importa).</summary>
    public static void LimparAntigo(string? exe = null)
    {
        try
        {
            exe ??= Executavel;
            if (string.IsNullOrEmpty(exe)) return;
            var antigo = exe + SufixoAntigo;
            if (File.Exists(antigo)) File.Delete(antigo);
        }
        catch (Exception)
        {
            // fica para a próxima abertura
        }
    }

    private static HttpClient Cliente(TimeSpan prazo, bool redirecionar = true)
    {
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = redirecionar }) { Timeout = prazo };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LTail", VersaoEmUso is { Length: > 0 } v ? v : "local"));
        return http;
    }

    /// <summary>
    /// A última release publicada, ou null se não há nenhuma. Pela página, não pela API: a API sem login
    /// tem cota de 60 consultas por hora por IP, dividida com tudo o que roda na rede (esgotada, a busca
    /// falhava com "rate limit"). A página /releases/latest redireciona para /releases/tag/&lt;tag&gt;, e o
    /// endereço do executável é fixo (o workflow dá o nome); um HEAD nele confirma que existe e dá o tamanho.
    /// </summary>
    public static async Task<Release?> UltimaReleaseAsync(CancellationToken cancelar = default)
    {
        using var pagina = Cliente(PrazoDaConsulta, redirecionar: false);
        using var resp = await pagina.GetAsync($"https://github.com/{Slug}/releases/latest", HttpCompletionOption.ResponseHeadersRead, cancelar);
        var codigo = (int)resp.StatusCode;
        if (codigo is < 300 or >= 400 || resp.Headers.Location is not { } destino)
            throw new HttpRequestException($"O GitHub respondeu {codigo} ao procurar a última versão.");
        if (TagDoEndereco(destino) is not { } tag) return null; // sem release, a página manda para a lista vazia

        var nome = $"LTail-{tag}{SufixoDoExecutavel}";
        var url = $"https://github.com/{Slug}/releases/download/{Uri.EscapeDataString(tag)}/{nome}";
        using var http = Cliente(PrazoDaConsulta);
        using var cabeca = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url), HttpCompletionOption.ResponseHeadersRead, cancelar);
        var arquivos = cabeca.IsSuccessStatusCode
            ? [new ArquivoDaRelease(nome, cabeca.Content.Headers.ContentLength ?? 0, url)]
            : new List<ArquivoDaRelease>(); // a release não tem o executável deste sistema: o clique abre a página
        return new Release(tag, $"https://github.com/{Slug}/releases/tag/{Uri.EscapeDataString(tag)}", "", arquivos);
    }

    /// <summary>A tag no endereço para onde /releases/latest redireciona (…/releases/tag/1.0.0.2).</summary>
    internal static string? TagDoEndereco(Uri destino)
    {
        if (!destino.IsAbsoluteUri) destino = new Uri(new Uri("https://github.com"), destino);
        var partes = destino.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var i = Array.IndexOf(partes, "tag");
        return i > 0 && partes[i - 1] == "releases" && i + 1 < partes.Length ? Uri.UnescapeDataString(partes[i + 1]) : null;
    }

    /// <summary>
    /// Baixa o executável para um provisório na pasta do atual (a troca é por renomeação, que não cruza
    /// partições). O tamanho anunciado é a conferência: pega download cortado.
    /// </summary>
    public static async Task<string> BaixarAsync(ArquivoDaRelease arquivo, string pasta, IProgress<double>? progresso = null,
                                                 CancellationToken cancelar = default)
    {
        if (!arquivo.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A release aponta para um endereço que não é HTTPS.");
        var destino = Path.Combine(pasta, "." + arquivo.Nome + ".baixando");
        if (File.Exists(destino)) File.Delete(destino);
        try
        {
            using var http = Cliente(PrazoDoDownload);
            using var resp = await http.GetAsync(arquivo.Url, HttpCompletionOption.ResponseHeadersRead, cancelar);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? arquivo.Tamanho;
            await using (var origem = await resp.Content.ReadAsStreamAsync(cancelar))
            await using (var saida = File.Create(destino))
            {
                var buffer = new byte[81920];
                long lido = 0;
                int n;
                while ((n = await origem.ReadAsync(buffer, cancelar)) > 0)
                {
                    await saida.WriteAsync(buffer.AsMemory(0, n), cancelar);
                    lido += n;
                    if (total > 0) progresso?.Report((double)lido / total);
                }
            }
            var baixado = new FileInfo(destino).Length;
            if (arquivo.Tamanho > 0 && baixado != arquivo.Tamanho)
                throw new InvalidOperationException($"O download veio incompleto ({baixado:N0} de {arquivo.Tamanho:N0} bytes).");
            return destino;
        }
        catch
        {
            try { File.Delete(destino); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>
    /// Põe o novo no lugar do atual. O atual vira ".old" em vez de sumir: está em execução, e é o caminho
    /// de volta se algo falhar no meio.
    /// </summary>
    public static void Trocar(string exeAtual, string exeNovo)
    {
        var antigo = exeAtual + SufixoAntigo;
        if (File.Exists(antigo)) File.Delete(antigo);
        // o download não traz a permissão de execução
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(exeNovo, File.GetUnixFileMode(exeAtual) | UnixFileMode.UserExecute);
        File.Move(exeAtual, antigo);
        try
        {
            File.Move(exeNovo, exeAtual);
        }
        catch (Exception)
        {
            File.Move(antigo, exeAtual); // melhor a versão antiga que nenhuma
            throw;
        }
    }

    /// <summary>Abre o executável (o novo, depois da troca) numa pasta; quem chamou encerra este processo.</summary>
    public static void Abrir(string exe, string? pasta)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (!string.IsNullOrEmpty(pasta) && Directory.Exists(pasta)) psi.WorkingDirectory = pasta;
        Process.Start(psi)?.Dispose();
    }
}
