using System.Net;
using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using CostCast.Infrastructure.Tests.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.AzureDevOps;

/// <summary>Reversible stand-in for Data Protection (the real one is tested by ASP.NET).</summary>
public sealed class PlainProtector : ISecretProtector
{
    public bool Broken { get; set; }
    public string Protect(string plain) => "enc:" + new string(plain.Reverse().ToArray());
    public string? Unprotect(string v) => Broken || !v.StartsWith("enc:") ? null : new string(v[4..].Reverse().ToArray());
}

/// <summary>Records which token each call carried; tokens starting with "bad" are refused like Azure DevOps does.</summary>
public sealed class RecordingAzure : IAzureDevOpsClient
{
    public List<(string Call, string? Token)> Calls { get; } = [];
    private int _next = 1000;

    private void Check(string call, string? token)
    {
        Calls.Add((call, token));
        if (token?.StartsWith("bad") == true) throw new AzureDevOpsException("Azure DevOps anahtarınız geçersiz ya da süresi dolmuş.", HttpStatusCode.Unauthorized, null, tokenRejected: true);
    }

    public Task<IReadOnlyList<AzureProject>> ListProjectsAsync(string? userToken = null, CancellationToken ct = default)
    {
        Check("list", userToken);
        return Task.FromResult<IReadOnlyList<AzureProject>>([new("SENSOR-PLATFORM", null, null)]);
    }

    public string ProjectUrl(string project) => "https://ado/" + project;

    public Task<int> CreateWorkItemAsync(string project, string title, string description, string? userToken = null, CancellationToken ct = default)
    {
        Check("create", userToken);
        if (project == "SILINMIS") throw new AzureDevOpsException("\"SILINMIS\" projesi Azure DevOps'ta bulunamadı.", HttpStatusCode.NotFound);
        return Task.FromResult(++_next);
    }

    public string WorkItemUrl(string project, int id) => ProjectUrl(project) + "/_workitems/edit/" + id;
}

public class AzureTokenTests
{
    private const string Token = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOP";
    private readonly CostCastDbContext _db;
    private readonly RecordingAzure _azure = new();
    private readonly PlainProtector _protector = new();
    private readonly IOptions<AzureDevOpsOptions> _options = Options.Create(new AzureDevOpsOptions { Enabled = true, Auth = "UserPat", BaseUrl = "https://ado/Koleksiyon" });
    private readonly AzureTokenService _tokens;
    private readonly User _kaya;
    private readonly RevService _revs;
    private readonly int _pid;

    public AzureTokenTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        _tokens = new AzureTokenService(_db, _protector, _azure, _options, clock);
        _kaya = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        _db.Users.Add(_kaya);
        _db.SaveChanges();
        _revs = new RevService(_db, _azure, clock);
        var actor = new Actor(_kaya.Id, UserRoles.ProjectManager);
        _pid = new ProjectService(_db, new RevCalculator(_db), clock).CreateAsync(actor, new NewProject("P", "M", new DateOnly(2027, 1, 1), 24,
            [_kaya.Id], [1], RevKind.Contract, null, "SENSOR-PLATFORM")).Result;
        _revs.AddNoteAsync(actor, _pid, 0, "Toplantı notu", publish: true).Wait();
    }

    private NotePublisher Publisher() => new(_db, _azure, _tokens, _options, NullLogger<NotePublisher>.Instance);

    [Fact]
    public async Task A_token_is_checked_with_the_server_then_stored_encrypted_and_never_returned()
    {
        await _tokens.SetAsync(_kaya.Id, " " + Token + " ", new DateOnly(2027, 3, 1));

        Assert.Equal(("list", Token), _azure.Calls.Single());
        var stored = _db.Users.AsNoTracking().Single(u => u.Id == _kaya.Id);
        Assert.NotEqual(Token, stored.AzureToken);
        Assert.StartsWith("enc:", stored.AzureToken);
        var status = await _tokens.StatusAsync(_kaya.Id);
        Assert.True(status.HasToken);
        Assert.Equal(new DateOnly(2027, 3, 1), status.ExpiresOn);
        Assert.Equal("https://ado/Koleksiyon/_usersSettings/tokens", status.TokensPageUrl);
        Assert.DoesNotContain(Token, System.Text.Json.JsonSerializer.Serialize(status));
    }

    [Theory]
    [InlineData("kısa", null, "benzemiyor")]
    [InlineData("abcdefghij klmnopqrstuvwxyz0123456789", null, "benzemiyor")]
    [InlineData(Token, "2026-11-01", "Son kullanma tarihi geçmiş")]
    [InlineData("bad" + Token, null, "kabul etmedi")]
    public async Task Unusable_tokens_are_refused(string token, string? expires, string message)
    {
        var ex = await Assert.ThrowsAsync<AzureTokenException>(() => _tokens.SetAsync(_kaya.Id, token, expires is null ? null : DateOnly.Parse(expires)));
        Assert.Contains(message, ex.Message);
        Assert.False((await _tokens.StatusAsync(_kaya.Id)).HasToken);
    }

    [Fact]
    public async Task Notes_wait_for_the_authors_token_and_are_published_with_it()
    {
        Assert.Equal(0, await Publisher().PublishPendingAsync());
        var note = _db.Notes.AsNoTracking().Single();
        Assert.Equal(PublishState.Pending, note.PublishState);
        Assert.Equal("E. Kaya için geçerli bir Azure DevOps anahtarı yok; Hesabım sayfasından girilince yayımlanır.", note.PublishError);
        Assert.Empty(_azure.Calls); // nothing is sent without a token

        await _tokens.SetAsync(_kaya.Id, Token, null);
        Assert.Equal(1, await Publisher().PublishPendingAsync());
        Assert.Equal(("create", Token), _azure.Calls.Last());
        Assert.Equal(PublishState.Published, _db.Notes.AsNoTracking().Single().PublishState);
    }

    [Fact]
    public async Task A_refused_token_is_marked_and_not_used_again_until_replaced()
    {
        // Saved while valid, later revoked on the server.
        _kaya.AzureToken = _protector.Protect("bad" + Token);
        await _db.SaveChangesAsync();

        Assert.Equal(0, await Publisher().PublishPendingAsync());
        var status = await _tokens.StatusAsync(_kaya.Id);
        Assert.Contains("geçersiz", status.Error);
        Assert.Null(await _tokens.TokenAsync(_kaya.Id));

        var calls = _azure.Calls.Count;
        await Publisher().PublishPendingAsync();
        Assert.Equal(calls, _azure.Calls.Count); // not retried with the refused token

        await _tokens.SetAsync(_kaya.Id, Token, null);
        Assert.Null((await _tokens.StatusAsync(_kaya.Id)).Error);
        Assert.Equal(1, await Publisher().PublishPendingAsync());
    }

    [Fact]
    public async Task Notes_waiting_for_a_token_dont_block_other_peoples_notes()
    {
        // 25 notes of E. Kaya (no token) are older than S. Arslan's note; the queue takes 20 per run.
        var actor = new Actor(_kaya.Id, UserRoles.ProjectManager);
        for (var i = 0; i < 25; i++) await _revs.AddNoteAsync(actor, _pid, 0, "Not " + i, publish: true);
        var arslan = new User { Account = "kurum\\sarslan", DisplayName = "S. Arslan", Roles = UserRoles.ProjectManager };
        _db.Users.Add(arslan);
        await _db.SaveChangesAsync();
        await new ProjectService(_db, new RevCalculator(_db), TimeProvider.System).SetPmsAsync(actor, _pid, [_kaya.Id, arslan.Id]);
        await _tokens.SetAsync(arslan.Id, Token, null);
        await _revs.AddNoteAsync(new Actor(arslan.Id, UserRoles.ProjectManager), _pid, 0, "Arslan'ın notu", publish: true);

        Assert.Equal(1, await Publisher().PublishPendingAsync(max: 20));
        Assert.Equal(PublishState.Published, _db.Notes.AsNoTracking().Single(n => n.Text == "Arslan'ın notu").PublishState);
        Assert.All(_db.Notes.AsNoTracking().Where(n => n.AuthorId == _kaya.Id).ToList(), n => Assert.Contains("anahtarı yok", n.PublishError));
    }

    [Fact]
    public async Task A_permanently_refused_note_fails_and_is_retried_when_the_link_changes()
    {
        await _tokens.SetAsync(_kaya.Id, Token, null);
        var p = _db.Projects.Single();
        p.AzureDevOpsProject = "SILINMIS";
        await _db.SaveChangesAsync();

        await Publisher().PublishPendingAsync();
        var note = _db.Notes.AsNoTracking().Single();
        Assert.Equal(PublishState.Failed, note.PublishState);
        Assert.Contains("bulunamadı", note.PublishError);
        var calls = _azure.Calls.Count;
        await Publisher().PublishPendingAsync();
        Assert.Equal(calls, _azure.Calls.Count); // not hammered every 15 seconds

        await new ProjectService(_db, new RevCalculator(_db), TimeProvider.System).SetAzureProjectAsync(new Actor(_kaya.Id, UserRoles.ProjectManager), p.Id, "SENSOR-PLATFORM");
        Assert.Equal(1, await Publisher().PublishPendingAsync());
    }

    [Fact]
    public async Task A_token_that_cannot_be_decrypted_asks_for_a_new_one()
    {
        await _tokens.SetAsync(_kaya.Id, Token, null);
        _protector.Broken = true; // e.g. the server's key folder was lost
        Assert.Null(await _tokens.TokenAsync(_kaya.Id));
        Assert.Contains("yeniden girin", (await _tokens.StatusAsync(_kaya.Id)).Error);
    }

    [Fact]
    public async Task With_the_connection_off_tokens_are_stored_without_a_check()
    {
        var off = new AzureTokenService(_db, _protector, _azure, Options.Create(new AzureDevOpsOptions { Enabled = false }), TimeProvider.System);
        await off.SetAsync(_kaya.Id, Token, null);
        Assert.Empty(_azure.Calls);
        Assert.False((await off.StatusAsync(_kaya.Id)).Verified);
    }
}
