using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CostCast.Infrastructure.AzureDevOps;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.AzureDevOps;

/// <summary>The real client against a simulated Azure DevOps Server (requests are recorded, answers scripted).</summary>
public class HttpAzureDevOpsClientTests
{
    private sealed class FakeServer(Func<HttpRequestMessage, string?, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request, body));
            return answer(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpAzureDevOpsClient Client(FakeServer server, string auth = "Pat") => new(Options.Create(new AzureDevOpsOptions
    {
        Enabled = true, BaseUrl = "https://azuredevops.kurum.local/KurumKoleksiyonu/", ApiVersion = "7.1", Auth = auth, PersonalAccessToken = "secret-token"
    }), server);

    [Fact]
    public async Task Lists_projects_sorted_in_turkish()
    {
        var server = new FakeServer((_, _) => Json("""
            {"count":2,"value":[
              {"id":"1","name":"TELEMETRI-2","description":"Telemetri","lastUpdateTime":"2026-11-27T06:00:00Z"},
              {"id":"2","name":"ÇEVRE-İZLEME","lastUpdateTime":"2026-12-01T06:00:00Z"},
              {"id":"3","name":"SAHA-IZLEME","description":"Saha"}]}
            """));
        var projects = await Client(server).ListProjectsAsync();

        Assert.Equal(["ÇEVRE-İZLEME", "SAHA-IZLEME", "TELEMETRI-2"], projects.Select(p => p.Name));
        Assert.Null(projects[0].Description);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 6, 0, 0, TimeSpan.Zero), projects[2].LastUpdated);
        var req = server.Requests.Single().Request;
        Assert.Equal("https://azuredevops.kurum.local/KurumKoleksiyonu/_apis/projects?$top=500&api-version=7.1", req.RequestUri!.ToString());
        Assert.Equal("Basic", req.Headers.Authorization!.Scheme);
        Assert.Equal(":secret-token", Encoding.ASCII.GetString(Convert.FromBase64String(req.Headers.Authorization.Parameter!)));
    }

    [Fact]
    public async Task Creates_a_task_with_a_json_patch_and_html_description()
    {
        var server = new FakeServer((_, _) => Json("""{"id":48231,"rev":1}"""));
        var id = await Client(server).CreateWorkItemAsync("SENSOR PLATFORM", "Rev.3 toplantısı · 2 Ara 2026", "Kapsam <netleşti>\nSaha testi & seyahat");

        Assert.Equal(48231, id);
        var (req, body) = server.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://azuredevops.kurum.local/KurumKoleksiyonu/SENSOR%20PLATFORM/_apis/wit/workitems/$Task?api-version=7.1", req.RequestUri!.AbsoluteUri);
        Assert.Equal("application/json-patch+json", req.Content!.Headers.ContentType!.MediaType);
        var patch = JsonNode.Parse(body!)!.AsArray();
        Assert.Equal("/fields/System.Title", patch[0]!["path"]!.GetValue<string>());
        Assert.Equal("Rev.3 toplantısı · 2 Ara 2026", patch[0]!["value"]!.GetValue<string>());
        Assert.Equal("Kapsam &lt;netleşti&gt;<br>Saha testi &amp; seyahat", patch[1]!["value"]!.GetValue<string>());
        Assert.Equal("https://azuredevops.kurum.local/KurumKoleksiyonu/SENSOR%20PLATFORM/_workitems/edit/48231", Client(server).WorkItemUrl("SENSOR PLATFORM", 48231));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "girişini kabul etmedi")]
    [InlineData(HttpStatusCode.Forbidden, "\"P\" projesinde iş öğesi oluşturamıyor")]
    [InlineData(HttpStatusCode.NotFound, "\"P\" projesi Azure DevOps'ta bulunamadı")]
    [InlineData(HttpStatusCode.InternalServerError, "hata verdi (500). Sunucu meşgul")]
    public async Task Errors_become_turkish_messages(HttpStatusCode status, string expected)
    {
        var server = new FakeServer((_, _) => Json("""{"message":"Sunucu meşgul"}""", status));
        var ex = await Assert.ThrowsAsync<AzureDevOpsException>(() => Client(server).CreateWorkItemAsync("P", "t", "d"));
        Assert.Contains(expected, ex.Message);
        Assert.Equal(status, ex.Status);
    }

    [Fact]
    public async Task Per_user_mode_sends_the_users_token_and_reports_a_refused_one()
    {
        var server = new FakeServer((req, _) => req.Headers.Authorization!.Parameter == Convert.ToBase64String(Encoding.ASCII.GetBytes(":good-token"))
            ? Json("""{"value":[]}""")
            : new HttpResponseMessage(HttpStatusCode.NonAuthoritativeInformation) { Content = new StringContent("<html>Sign in</html>", Encoding.UTF8, "text/html") });
        var client = Client(server, auth: "UserPat");

        await client.ListProjectsAsync("good-token");
        var rejected = await Assert.ThrowsAsync<AzureDevOpsException>(() => client.ListProjectsAsync("expired-token"));
        Assert.True(rejected.TokenRejected);
        Assert.Contains("Hesabım", rejected.Message);

        var none = await Assert.ThrowsAsync<AzureDevOpsException>(() => client.ListProjectsAsync(null));
        Assert.True(none.TokenRejected);
        Assert.Equal(2, server.Requests.Count); // nothing sent without a token
    }

    [Fact]
    public async Task A_login_page_instead_of_json_is_reported()
    {
        var server = new FakeServer((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Oturum aç</html>", Encoding.UTF8, "text/html") });
        var ex = await Assert.ThrowsAsync<AzureDevOpsException>(() => Client(server).ListProjectsAsync());
        Assert.Contains("JSON yerine", ex.Message);
    }

    [Fact]
    public async Task An_unreachable_server_is_reported()
    {
        var server = new FakeServer((_, _) => throw new HttpRequestException("No such host"));
        var ex = await Assert.ThrowsAsync<AzureDevOpsException>(() => Client(server).ListProjectsAsync());
        Assert.Equal("Azure DevOps Server'a ulaşılamadı.", ex.Message);
    }

    [Fact]
    public async Task A_token_is_required_for_pat_sign_in_and_windows_sends_none()
    {
        Assert.Throws<InvalidOperationException>(() => new HttpAzureDevOpsClient(Options.Create(new AzureDevOpsOptions { Auth = "Pat" }), new FakeServer((_, _) => Json("{}"))));
        var server = new FakeServer((_, _) => Json("""{"value":[]}"""));
        var windows = new HttpAzureDevOpsClient(Options.Create(new AzureDevOpsOptions { Auth = "Windows" }), server);
        await windows.ListProjectsAsync();
        Assert.Null(server.Requests.Single().Request.Headers.Authorization);
    }
}
