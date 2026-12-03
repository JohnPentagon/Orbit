using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orbit.Api;
using Xunit;

namespace Orbit.Tests;

public sealed class MeridianHandoverTests
{
    const string Root = "/api/projects/uat-project/meridian-handover";
    const string Secret = "red-eye-test-secret";
    const string Owner = "33333333-3333-3333-3333-333333333333";

    sealed class Vendor : HttpMessageHandler
    {
        public string Content = "%PDF-1.7 fixture original";
        public int Revision = 1;
        public int StorageCalls;
        public bool Partial;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var uri = request.RequestUri!;
            if (uri.Host == "handover-test.s3.amazonaws.com")
            {
                Assert.False(request.Headers.Contains("Authorization"));
                StorageCalls++;
                return Task.FromResult(new HttpResponseMessage(Partial ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes(Content)),
                });
            }
            Assert.Equal("api.redeyedms.com", uri.Host);
            Assert.Equal("Bearer " + Secret, request.Headers.GetValues("Authorization").Single());
            object body = uri.AbsolutePath switch
            {
                "/api/v1/artefacts/777" => new
                {
                    id = 777,
                    number = "D-777",
                    title = "A drawing",
                    type = "drawing",
                    revisions = new[] { new { id = Revision, status = "Approved", version = Revision } },
                    ignored = "https://example.test/?secret=" + Secret,
                },
                "/api/v1/artefacts/777/download" => new
                {
                    id = 777,
                    url = "https://handover-test.s3.amazonaws.com/source.pdf?X-Amz-Signature=private-fixture",
                },
                _ => throw new InvalidOperationException("Unexpected vendor route"),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }

    sealed class Fixture : IAsyncDisposable
    {
        readonly Factory factory = new();
        readonly WebApplicationFactory<Program> host;
        public Vendor Transport { get; } = new();
        public HttpClient Client { get; }

        public Fixture()
        {
            host = factory.WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Orbit:EnableFileTransfers"] = "true",
                }));
                b.ConfigureServices(s =>
                {
                    s.AddHttpClient("vendor").ConfigurePrimaryHttpMessageHandler(() => Transport);
                    s.AddHttpClient("transfer").ConfigurePrimaryHttpMessageHandler(() => Transport);
                });
            });
            Client = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            Client.DefaultRequestHeaders.Add("Test-Object", Owner);
        }

        public async Task Init()
        {
            var workspace = await Client.GetAsync("/api/workspace");
            workspace.EnsureSuccessStatusCode();
            var session = await Client.GetFromJsonAsync<JsonObject>("/api/session");
            Client.DefaultRequestHeaders.Add("X-ORBIT-CSRF", session!.S("csrf_token"));
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OrbitDb>();
            var cipher = scope.ServiceProvider.GetRequiredService<Cipher>();
            db.Add(TransferScenario.Tenant, "uat-project", "connection", "re", new()
            {
                ["provider"] = "redeye",
                ["configuration"] = new JsonObject
                {
                    ["base_url"] = "https://api.redeyedms.com",
                    ["auth_header"] = "Authorization",
                    ["auth_prefix"] = "Bearer",
                    ["approved_test_access"] = true,
                    ["vendor_settings_confirmed"] = true,
                },
            }).Secret = cipher.Protect(Secret);
            db.Add(TransferScenario.Tenant, "", "member", "44444444-4444-4444-4444-444444444444", new()
            {
                ["role"] = "viewer",
                ["projects"] = new JsonArray("uat-project"),
            });
            await db.SaveChangesAsync();
        }

        public async Task<JsonObject> Preview()
        {
            var r = await Client.PostAsJsonAsync(Root + "/preview", new { source_id = "re", artefact_id = 777, file_name = "Approved.pdf" });
            Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<JsonObject>())!;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await host.DisposeAsync();
            await factory.DisposeAsync();
            if (Directory.Exists(factory.Folder))
                Directory.Delete(factory.Folder, recursive: true);
        }
    }

    [Fact]
    public async Task Zip_contains_reviewed_bytes_and_no_vendor_credentials_or_signed_urls()
    {
        await using var f = new Fixture();
        await f.Init();
        var preview = await f.Preview();
        Assert.Equal("D-777", preview.S("number"));
        Assert.Equal("Approved.pdf", preview.S("file_name"));
        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(f.Transport.Content))).ToLowerInvariant();
        Assert.Equal(sha, preview.S("sha256"));
        var url = Root + "/" + preview.S("id") + "/download";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Client.PostAsJsonAsync(url, new { confirmed = false })).StatusCode);
        var response = await f.Client.PostAsJsonAsync(url, new { confirmed = true });
        Assert.True(response.IsSuccessStatusCode, response.IsSuccessStatusCode ? "" : await response.Content.ReadAsStringAsync());
        Assert.Equal("application/zip", response.Content.Headers.ContentType!.MediaType);
        using var bytes = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        using var zip = new ZipArchive(bytes, ZipArchiveMode.Read);
        Assert.Equal(2, zip.Entries.Count);
        using var file = new StreamReader(zip.GetEntry("Approved.pdf")!.Open());
        Assert.Equal(f.Transport.Content, await file.ReadToEndAsync());
        using var manifest = new StreamReader(zip.GetEntry("orbit-handover.json")!.Open());
        var json = await manifest.ReadToEndAsync();
        Assert.DoesNotContain(Secret, json);
        Assert.DoesNotContain("X-Amz-Signature", json);
        Assert.Equal(sha, JsonNode.Parse(json).S("sha256"));
        Assert.Equal("manual_reviewed_import", JsonNode.Parse(json).S("mode"));
        Assert.Equal(2, f.Transport.StorageCalls);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("bytes")]
    public async Task Changed_source_does_not_return_a_zip(string change)
    {
        await using var f = new Fixture();
        await f.Init();
        var preview = await f.Preview();
        if (change == "revision")
            f.Transport.Revision++;
        else
            f.Transport.Content += " changed";
        var response = await f.Client.PostAsJsonAsync(Root + "/" + preview.S("id") + "/download", new { confirmed = true });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_partial_content_and_invalid_file_name()
    {
        await using var f = new Fixture();
        await f.Init();
        var badName = await f.Client.PostAsJsonAsync(Root + "/preview", new { source_id = "re", artefact_id = 777, file_name = "../Approved.pdf" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badName.StatusCode);
        Assert.Equal(0, f.Transport.StorageCalls);
        f.Transport.Partial = true;
        var partial = await f.Client.PostAsJsonAsync(Root + "/preview", new { source_id = "re", artefact_id = 777, file_name = "Approved.pdf" });
        Assert.Equal(HttpStatusCode.BadGateway, partial.StatusCode);
    }

    [Fact]
    public async Task Requires_owner_project_and_csrf()
    {
        await using var f = new Fixture();
        await f.Init();
        var body = new { source_id = "re", artefact_id = 777, file_name = "Approved.pdf" };
        var scope = await f.Client.PostAsJsonAsync(Root.Replace("uat-project", "missing-project") + "/preview", body);
        Assert.Equal(HttpStatusCode.NotFound, scope.StatusCode);
        f.Client.DefaultRequestHeaders.Remove("X-ORBIT-CSRF");
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "/preview", body)).StatusCode);
        f.Client.DefaultRequestHeaders.Remove("Test-Object");
        f.Client.DefaultRequestHeaders.Add("Test-Object", "44444444-4444-4444-4444-444444444444");
        var session = await f.Client.GetFromJsonAsync<JsonObject>("/api/session");
        f.Client.DefaultRequestHeaders.Add("X-ORBIT-CSRF", session!.S("csrf_token"));
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client.PostAsJsonAsync(Root + "/preview", body)).StatusCode);
        Assert.Equal(0, f.Transport.StorageCalls);
    }
}
