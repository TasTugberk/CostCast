using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>A failure talking to Azure DevOps Server, with a message a PM can act on.</summary>
public sealed class AzureDevOpsException(string message, HttpStatusCode? status = null, Exception? inner = null, bool tokenRejected = false) : Exception(message, inner)
{
    public HttpStatusCode? Status { get; } = status;
    /// <summary>The user's own token was refused (expired, revoked or missing scopes): they must enter a new one.</summary>
    public bool TokenRejected { get; } = tokenRejected;
}

/// <summary>
/// Azure DevOps Server REST client (on-premises, api-version from settings, 7.1 for build 20260729.4).
/// Signs in as CostCast itself: with the app pool's Windows account (Auth = "Windows") or a personal access token
/// (Auth = "Pat", token in AzureDevOps:PersonalAccessToken, e.g. the environment variable AzureDevOps__PersonalAccessToken).
/// The project list therefore shows the projects that account can see.
/// </summary>
public sealed class HttpAzureDevOpsClient : IAzureDevOpsClient, IDisposable
{
    private readonly HttpClient _http;
    private readonly AzureDevOpsOptions _o;

    public HttpAzureDevOpsClient(IOptions<AzureDevOpsOptions> options) : this(options, null) { }

    /// <param name="handler">For tests; normally null (Windows credentials or a token are set up here).</param>
    public HttpAzureDevOpsClient(IOptions<AzureDevOpsOptions> options, HttpMessageHandler? handler)
    {
        _o = options.Value;
        if (!Uri.TryCreate(_o.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri))
            throw new InvalidOperationException("AzureDevOps:BaseUrl geçerli bir adres değil.");
        var windows = string.Equals(_o.Auth, "Windows", StringComparison.OrdinalIgnoreCase);
        handler ??= new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            Credentials = windows ? CredentialCache.DefaultCredentials : null,
            PreAuthenticate = windows
        };
        _http = new HttpClient(handler) { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(Math.Clamp(_o.TimeoutSeconds, 5, 120)) };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!windows && !_o.PerUser)
        {
            if (string.IsNullOrWhiteSpace(_o.PersonalAccessToken))
                throw new InvalidOperationException("AzureDevOps:Auth = Pat için AzureDevOps:PersonalAccessToken gerekli.");
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + _o.PersonalAccessToken)));
        }
    }

    public async Task<IReadOnlyList<AzureProject>> ListProjectsAsync(string? userToken = null, CancellationToken ct = default)
    {
        var json = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"_apis/projects?$top=500&api-version={_o.ApiVersion}"), null, userToken, ct);
        return (json["value"]?.AsArray() ?? [])
            .Select(p => new AzureProject(
                p?["name"]?.GetValue<string>() ?? "?",
                p?["description"]?.GetValue<string>(),
                DateTimeOffset.TryParse(p?["lastUpdateTime"]?.GetValue<string>(), out var t) ? t : null))
            .OrderBy(p => p.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true))
            .ToList();
    }

    public string ProjectUrl(string project) => _o.BaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(project);

    public async Task<int> CreateWorkItemAsync(string project, string title, string description, string? userToken = null, CancellationToken ct = default)
    {
        // JSON Patch document; the description field is HTML.
        var html = string.Join("<br>", description.Replace("\r\n", "\n").Split('\n').Select(WebUtility.HtmlEncode));
        var patch = new JsonArray(
            new JsonObject { ["op"] = "add", ["path"] = "/fields/System.Title", ["value"] = title.Length > 250 ? title[..250] : title },
            new JsonObject { ["op"] = "add", ["path"] = "/fields/System.Description", ["value"] = html });
        var req = new HttpRequestMessage(HttpMethod.Post,
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/${Uri.EscapeDataString(_o.WorkItemType)}?api-version={_o.ApiVersion}")
        {
            Content = new StringContent(patch.ToJsonString(), Encoding.UTF8, "application/json-patch+json")
        };
        var json = await SendAsync(req, project, userToken, ct);
        return json["id"]?.GetValue<int>() ?? throw new AzureDevOpsException("Azure DevOps iş öğesi numarası dönmedi.");
    }

    public string WorkItemUrl(string project, int id) => ProjectUrl(project) + "/_workitems/edit/" + id;

    private async Task<JsonNode> SendAsync(HttpRequestMessage req, string? project, string? userToken, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(userToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + userToken.Trim())));
        else if (_o.PerUser)
            throw new AzureDevOpsException("Azure DevOps anahtarınız girilmemiş. Hesabım sayfasından girin.", null, null, tokenRejected: true);

        HttpResponseMessage res;
        try { res = await _http.SendAsync(req, ct); }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) { throw new AzureDevOpsException("Azure DevOps Server zamanında yanıt vermedi.", null, ex); }
        catch (HttpRequestException ex) { throw new AzureDevOpsException("Azure DevOps Server'a ulaşılamadı.", null, ex); }

        using (res)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            var personal = !string.IsNullOrWhiteSpace(userToken);
            if (personal && res.StatusCode is HttpStatusCode.Unauthorized)
                throw new AzureDevOpsException("Azure DevOps anahtarınız geçersiz ya da süresi dolmuş. Hesabım sayfasından yenisini girin.", res.StatusCode, null, tokenRejected: true);
            if (!res.IsSuccessStatusCode)
                throw new AzureDevOpsException(res.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => "Azure DevOps Server CostCast'in girişini kabul etmedi (yetki).",
                    HttpStatusCode.Forbidden => personal
                        ? (project is null ? "Azure DevOps anahtarınızın bu işlem için izni yok (kapsamları kontrol edin)." : $"Azure DevOps anahtarınızla \"{project}\" projesinde iş öğesi oluşturulamıyor (kapsamları ya da proje üyeliğinizi kontrol edin).")
                        : (project is null ? "CostCast'in Azure DevOps hesabının bu işlem için izni yok." : $"CostCast'in hesabı \"{project}\" projesinde iş öğesi oluşturamıyor."),
                    HttpStatusCode.NotFound => project is null ? "Azure DevOps adresi bulunamadı; AzureDevOps:BaseUrl ayarını kontrol edin." : $"\"{project}\" projesi Azure DevOps'ta bulunamadı.",
                    _ => $"Azure DevOps Server hata verdi ({(int)res.StatusCode}). {ServerMessage(body)}".Trim()
                }, res.StatusCode);
            // A sign-in page instead of JSON means the request was redirected to a login form.
            // (Azure DevOps answers an invalid token this way too: 203 with a sign-in page.)
            if (res.Content.Headers.ContentType?.MediaType?.Contains("json") != true)
                throw personal
                    ? new AzureDevOpsException("Azure DevOps anahtarınız geçersiz ya da süresi dolmuş. Hesabım sayfasından yenisini girin.", res.StatusCode, null, tokenRejected: true)
                    : new AzureDevOpsException("Azure DevOps Server JSON yerine başka bir sayfa döndürdü; giriş ayarlarını kontrol edin.", res.StatusCode);
            try { return JsonNode.Parse(body) ?? new JsonObject(); }
            catch (JsonException ex) { throw new AzureDevOpsException("Azure DevOps Server'ın yanıtı okunamadı.", res.StatusCode, ex); }
        }
    }

    private static string ServerMessage(string body)
    {
        try { return JsonNode.Parse(body)?["message"]?.GetValue<string>() ?? ""; }
        catch (JsonException) { return ""; }
    }

    public void Dispose() => _http.Dispose();
}
