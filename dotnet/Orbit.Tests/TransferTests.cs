using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orbit.Api;
using Xunit;

namespace Orbit.Tests;

public sealed class TransferTransport : HttpMessageHandler
{
    public byte[] Bytes = Encoding.UTF8.GetBytes("Fixture original file bytes");
    public int Uploads;
    public int Assignments;
    public bool LostUploadResponse;
    public int RejectUploadStatus;
    public string? RejectionBody;
    public string RejectionContentType = "application/json";
    public bool RejectWithArtefact;
    public bool Duplicate;
    public bool BadStorage;
    public bool ChangedVersion;
    public bool BadReadback;
    public bool OversizedSource;
    public bool InventoryCrash;
    public bool WrongWorkflow;
    public string? DuplicateResponse;
    public bool FailGroups;
    public Func<Task>? DuringDownload;
    public Func<Task>? DuringUpload;
    public JsonObject? Payload;
    public JsonArray Groups = new();

    HttpResponseMessage Json(JsonNode value) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(value.ToJsonString(), Encoding.UTF8, "application/json"),
        };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken ct
    )
    {
        var u = request.RequestUri!;
        var path = Uri.UnescapeDataString(u.AbsolutePath);
        if (u.Host.EndsWith("s3.amazonaws.com", StringComparison.Ordinal))
        {
            Assert.False(request.Headers.Contains("Authorization"));
            if (DuringDownload != null)
            {
                var action = DuringDownload;
                DuringDownload = null;
                await action();
            }
            if (OversizedSource && path == "/source.bin")
            {
                var content = new ByteArrayContent(Bytes);
                content.Headers.ContentLength = TransferVendor.MaxBytes + 1L;
                return new(HttpStatusCode.OK) { Content = content };
            }
            return new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(
                    BadReadback && path == "/destination.bin" ? [1, 2, 3] : Bytes
                ),
            };
        }
        Assert.Equal("https", u.Scheme);
        Assert.Equal(
            u.Host == "api.redeyedms.com"
                ? "Bearer redeye-fixture-key"
                : "Bearer aps-fixture-token",
            request.Headers.GetValues("Authorization").Single()
        );
        if (u.Host == "developer.api.autodesk.com")
        {
            if (path.Contains("/items/"))
            {
                var item = path[(path.LastIndexOf('/') + 1)..];
                return Json(
                    new JsonObject
                    {
                        ["data"] = new JsonObject
                        {
                            ["id"] = item,
                            ["type"] = "items",
                            ["attributes"] = new JsonObject
                            {
                                ["displayName"] = "Plan.pdf",
                                ["description"] = "Civil",
                            },
                            ["relationships"] = new JsonObject
                            {
                                ["tip"] = new JsonObject
                                {
                                    ["data"] = new JsonObject
                                    {
                                        ["id"] = ChangedVersion
                                            ? "urn:version?version=2"
                                            : "urn:version?version=1",
                                    },
                                },
                            },
                        },
                    }
                );
            }
            if (path.Contains("/versions/"))
                return Json(
                    new JsonObject
                    {
                        ["data"] = new JsonObject
                        {
                            ["id"] = ChangedVersion
                                ? "urn:version?version=2"
                                : "urn:version?version=1",
                            ["attributes"] = new JsonObject
                            {
                                ["displayName"] = "Plan.pdf",
                                ["storageSize"] = Bytes.Length,
                            },
                            ["relationships"] = new JsonObject
                            {
                                ["storage"] = new JsonObject
                                {
                                    ["data"] = new JsonObject
                                    {
                                        ["id"] =
                                            "urn:adsk.objects:os.object:bucket/fixture-original",
                                    },
                                },
                            },
                        },
                    }
                );
            if (path.EndsWith("/signeds3download"))
                return Json(
                    new JsonObject
                    {
                        ["status"] = "complete",
                        ["url"] = BadStorage
                            ? "https://127.0.0.1/private?X-Amz-Signature=no"
                            : "https://transfer-test.s3.amazonaws.com/source.bin?X-Amz-Signature=fixture",
                    }
                );
            if (path.EndsWith("/contents"))
                return Json(
                    new JsonObject
                    {
                        ["data"] = new JsonArray(
                            new JsonObject
                            {
                                ["id"] = "urn:item:one",
                                ["type"] = "items",
                                ["attributes"] = new JsonObject { ["displayName"] = "Plan.pdf" },
                            }
                        ),
                        ["links"] = new JsonObject { ["next"] = null },
                    }
                );
        }
        if (path == "/api/v1/metadata-keys" && InventoryCrash)
            throw new InvalidOperationException("private infrastructure details");
        if (path == "/api/v1/metadata-keys")
            return Json(
                new JsonArray(
                    new JsonObject { ["id"] = 1, ["name"] = "Discipline" },
                    new JsonObject { ["id"] = 2, ["name"] = "Source path" }
                )
            );
        if (path == "/api/v1/groups")
            return Json(new JsonArray(new JsonObject { ["id"] = 7, ["name"] = "Civil drawings" }));
        if (path == "/api/v2/files/exist")
        {
            if (DuplicateResponse != null)
                return Json(JsonNode.Parse(DuplicateResponse)!);
            var p = await request.Content!.ReadFromJsonAsync<JsonObject>(ct);
            return Json(
                new JsonObject
                {
                    ["items"] = Duplicate ? p!["hashes"]!.DeepClone() : new JsonArray(),
                }
            );
        }
        if (path == "/api/v2/upload")
        {
            Uploads++;
            if (RejectUploadStatus > 0 && RejectWithArtefact)
                return new((HttpStatusCode)RejectUploadStatus)
                {
                    Content = new StringContent(
                        "{\"artefact_id\":777,\"error\":\"Processing needs review\"}",
                        Encoding.UTF8,
                        "application/json"
                    ),
                };
            if (RejectUploadStatus > 0)
                return new((HttpStatusCode)RejectUploadStatus)
                {
                    Content = new StringContent(
                        RejectionBody
                            ?? "{\"title\":\"Bad Request\",\"error\":\"Missing DRAWING_NUM; redeye-fixture-key; https://private.s3.amazonaws.com/a?X-Amz-Signature=secret\"}",
                        Encoding.UTF8,
                        RejectionContentType
                    ),
                };
            if (DuringUpload != null)
                await DuringUpload();
            Assert.Equal("?async=false", u.Query);
            var form = Assert.IsType<MultipartFormDataContent>(request.Content);
            var file = form.Single(p => p.Headers.ContentDisposition!.Name!.Trim('"') == "file");
            Assert.Equal(Bytes, await file.ReadAsByteArrayAsync(ct));
            Assert.Equal("application/pdf", file.Headers.ContentType!.MediaType);
            var data = form.Single(p => p.Headers.ContentDisposition!.Name!.Trim('"') == "data");
            Payload = JsonNode.Parse(await data.ReadAsStringAsync(ct))!.AsObject();
            Assert.False(Payload.B("noFile"));
            Assert.Equal(Payload["artefactHash"].S("sha256"), Payload.S("fileHash"));
            Assert.Equal(
                Convert
                    .ToHexString(System.Security.Cryptography.MD5.HashData(Bytes))
                    .ToLowerInvariant(),
                Payload["artefactHash"].S("md5")
            );
            Assert.Equal(64, Payload["artefactHash"].S("sha256").Length);
            if (LostUploadResponse)
                throw new HttpRequestException("fixture upload result lost");
            return Json(new JsonObject { ["artefact_id"] = 777, ["revision_action"] = "created" });
        }
        if (path == "/api/v1/artefact-groups")
        {
            Assignments++;
            var p = await request.Content!.ReadFromJsonAsync<JsonObject>(ct);
            if (!FailGroups)
                Groups = p!["groupIds"]!.DeepClone().AsArray();
            return Json(new JsonObject { ["success"] = !FailGroups, ["errors"] = new JsonArray() });
        }
        if (path == "/api/v1/artefacts/777")
            return Json(
                new JsonObject
                {
                    ["id"] = 777,
                    ["number"] = (Payload?["metadata"] as JsonArray ?? new())
                        .FirstOrDefault(m => m.S("name") == "DRAWING_NUM")
                        ?["value"]?[0]?.ToString()
                        ?? "",
                    ["title"] = (Payload?["metadata"] as JsonArray ?? new())
                        .FirstOrDefault(m => m.S("name") == "DRAWING_TITLE")
                        ?["value"]?[0]?.ToString()
                        ?? "",
                    ["workflow"] = new JsonObject
                    {
                        ["id"] = WrongWorkflow ? 9999 : 5333,
                        ["name"] = WrongWorkflow
                            ? "Other workflow"
                            : (Payload?["metadata"] as JsonArray ?? new())
                                .FirstOrDefault(m => m.S("name") == "WORKFLOW")
                                ?["value"]?[0]?.ToString()
                                ?? "",
                    },
                    ["groups"] = new JsonArray(
                        Groups
                            .Select(g => (JsonNode)new JsonObject { ["id"] = g!.DeepClone() })
                            .ToArray()
                    ),
                    ["metadata"] = new JsonArray(
                        (Payload?["metadata"] as JsonArray ?? new())
                            .Where(m =>
                                !new[]
                                {
                                    "WORKFLOW",
                                    "TARGET_GROUP",
                                    "DRAWING_NUM",
                                    "DRAWING_TITLE",
                                }.Contains(m.S("name"))
                            )
                            .SelectMany(m =>
                                m!["value"]!
                                    .AsArray()
                                    .Select(v =>
                                        (JsonNode)
                                            new JsonObject
                                            {
                                                ["key_name"] = m.S("name"),
                                                ["value"] = v!.DeepClone(),
                                            }
                                    )
                            )
                            .ToArray()
                    ),
                }
            );
        if (path == "/api/v1/artefacts/777/download")
            return Json(
                new JsonObject
                {
                    ["id"] = 777,
                    ["url"] =
                        "https://transfer-test.s3.amazonaws.com/destination.bin?X-Amz-Signature=fixture",
                }
            );
        throw new InvalidOperationException(
            "Unexpected transfer fixture request "
                + request.Method
                + " "
                + u.GetLeftPart(UriPartial.Path)
        );
    }
}

public sealed class TransferScenario : IAsyncDisposable
{
    public const string Tenant = "11111111-1111-1111-1111-111111111111";
    public const string Root = "/api/projects/uat-project/transfers";
    public readonly Factory Factory = new();
    public readonly TransferTransport Vendor = new();
    public WebApplicationFactory<Program> Host;
    public HttpClient Client;

    public TransferScenario(bool enabled = true)
    {
        Host = Factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration(
                (_, c) =>
                    c.AddInMemoryCollection(
                        new Dictionary<string, string?>
                        {
                            ["Orbit:EnableFileTransfers"] = enabled.ToString(),
                        }
                    )
            );
            b.ConfigureServices(s =>
            {
                s.AddHttpClient("vendor").ConfigurePrimaryHttpMessageHandler(() => Vendor);
                s.AddHttpClient("transfer").ConfigurePrimaryHttpMessageHandler(() => Vendor);
            });
        });
        Client = Host.CreateClient(
            new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false }
        );
        Client.DefaultRequestHeaders.Add("Test-Object", "33333333-3333-3333-3333-333333333333");
    }

    public async Task Db(Func<OrbitDb, Task> work)
    {
        using var scope = Host.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<OrbitDb>());
    }

    public async Task Initialise()
    {
        await Client.GetAsync("/api/workspace");
        var session = await Client.GetFromJsonAsync<JsonObject>("/api/session");
        Client.DefaultRequestHeaders.Add("X-ORBIT-CSRF", session!.S("csrf_token"));
        using var scope = Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrbitDb>();
        var cipher = scope.ServiceProvider.GetRequiredService<Cipher>();
        foreach (var id in new[] { "source", "target" })
        {
            var c = new JsonObject
            {
                ["base_url"] = id == "source" ? AutodeskOAuth.Api : "https://api.redeyedms.com",
                ["vendor_settings_confirmed"] = true,
                ["approved_test_access"] = true,
                ["evidence_note"] = "Simulated transfer test",
                ["auth_header"] = "Authorization",
                ["auth_prefix"] = "Bearer",
                ["vendor_project"] = "b.project",
                ["folder"] = "urn:folder:root",
            };
            var r = db.Add(
                Tenant,
                "uat-project",
                "connection",
                id,
                new()
                {
                    ["kind"] = "read",
                    ["provider"] = id == "source" ? "forma" : "redeye",
                    ["name"] = id == "source" ? "Autodesk test" : "RedEye test",
                    ["configuration"] = c,
                }
            );
            r.Secret = cipher.Protect(id == "source" ? "aps-fixture-token" : "redeye-fixture-key");
        }
        db.Add(
            Tenant,
            "uat-project",
            "transfer-sample",
            "sample",
            new()
            {
                ["source_id"] = "source",
                ["generation"] = 1,
                ["expires"] = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds(),
                ["records"] = new JsonArray(
                    new JsonObject
                    {
                        ["id"] = "urn:item:one",
                        ["label"] = "Plan.pdf",
                        ["fields"] = new JsonObject { ["orbit.relative_path"] = "Civil/Plan.pdf" },
                    }
                ),
            }
        );
        await db.SaveChangesAsync();
    }

    public JsonObject Body(string structure = "flat") =>
        new()
        {
            ["source_id"] = "source",
            ["target_id"] = "target",
            ["sample_id"] = "sample",
            ["file_ids"] = new JsonArray("urn:item:one"),
            ["rules_confirmed"] = true,
            ["quality_mode"] = "validate",
            ["structure"] = structure,
            ["path_key"] = "Source path",
            ["group_map"] = new JsonObject { ["Civil"] = 7 },
            ["metadata"] = new JsonObject { ["Discipline"] = "Civil" },
        };

    public async Task<JsonObject> Ok(HttpResponseMessage r)
    {
        var txt = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, txt);
        return JsonNode.Parse(txt)!.AsObject();
    }

    public async Task<JsonObject> Preview(JsonObject? body = null) =>
        await Ok(await Client.PostAsJsonAsync(Root + "/preview", body ?? Body()));

    public Task<HttpResponseMessage> Send(
        JsonObject run,
        bool recheck = false,
        bool confirmed = true
    )
    {
        var item = run["items"]![0]!;
        return Client.PostAsJsonAsync(
            Root
                + "/"
                + run.S("id")
                + "/items/"
                + item.S("id")
                + (recheck ? "/recheck" : "/execute"),
            new
            {
                confirmed,
                preview_digest = item.S("preview_digest"),
                artefact_id = 777,
            }
        );
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Host.DisposeAsync();
        await Factory.DisposeAsync();
    }
}

public sealed class TransferTests
{
    [Theory]
    [InlineData("flat")]
    [InlineData("path_metadata")]
    [InlineData("group_map")]
    public async Task Copies_file_once_and_verifies_bytes_metadata_and_groups(string structure)
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview(x.Body(structure));
        Assert.Equal(0, x.Vendor.Uploads);
        Assert.Null(run["items"]![0]!["source"]);
        var item = await x.Ok(await x.Send(run));
        Assert.Equal("completed", item.S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal(777, item.N("artefact_id"));
        Assert.Equal(64, item.S("sha256").Length);
        if (structure == "group_map")
            Assert.Equal(1, x.Vendor.Assignments);
        if (structure == "path_metadata")
            Assert.Contains(x.Vendor.Payload!["metadata"]!.AsArray(), m =>
                m.S("name") == "Source path" && m!["value"]![0]!.ToString() == "Civil/Plan.pdf"
            );
        var repeated = await x.Ok(await x.Send(run));
        Assert.Equal("completed", repeated.S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        var other = await x.Preview();
        var duplicate = await x.Ok(await x.Send(other));
        Assert.Equal("skipped", duplicate.S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    static JsonObject BucketProfile(long version = 0) =>
        new()
        {
            ["expected_version"] = version,
            ["expected_connection_generation"] = 1,
            ["name"] = "Information contract",
            ["bucket_reference"] = "Approved test bucket",
            ["reviewed"] = true,
            ["number_key"] = "DRAWING_NUM",
            ["title_key"] = "DRAWING_TITLE",
            ["group_key"] = "TargetGroup",
            ["workflow_key"] = "",
            ["operation_key"] = "FlagFromMeridian",
            ["required_keys"] = new JsonArray(
                "DRAWING_NUM",
                "DRAWING_TITLE",
                "TargetGroup",
                "FlagFromMeridian"
            ),
            ["operations"] = new JsonArray(
                new JsonObject { ["name"] = "Create new", ["value"] = "Information" }
            ),
        };

    static JsonObject ProfiledBody(TransferScenario x)
    {
        var body = x.Body();
        body["quality_mode"] = "skip";
        body["operation"] = "Create new";
        body["group_id"] = 7;
        body["workflow"] = "Ignored legacy workflow";
        body["metadata"] = new JsonObject
        {
            ["DRAWING_NUM"] = "UAT-123",
            ["DRAWING_TITLE"] = "Test plan",
        };
        return body;
    }

    [Fact]
    public async Task Bucket_profile_routes_exact_keys_and_verifies_copy_without_legacy_workflow()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile()
            )
        );
        var run = await x.Preview(ProfiledBody(x));
        Assert.Equal("Create new", run.S("operation"));
        var metadata = run["items"]![0]!["payload"]!["metadata"]!.AsArray();
        Assert.Contains(metadata, m =>
            m.S("name") == "FlagFromMeridian" && m!["value"]![0]!.ToString() == "Information"
        );
        Assert.Contains(metadata, m => m.S("name") == "TargetGroup");
        Assert.DoesNotContain(metadata, m =>
            m.S("name") is "TARGET_GROUP" or "WORKFLOW" or "Workflow"
        );
        Assert.Equal("", run["items"]![0].S("workflow"));
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Fixed_bucket_workflow_is_verified_and_other_connection_keeps_its_own_profile()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var profile = BucketProfile();
        profile["expected_workflow_id"] = 5333;
        await x.Ok(
            await x.Client.PostAsJsonAsync(TransferScenario.Root + "/profiles/target", profile)
        );
        await x.Db(async db =>
        {
            var target = (
                await db.Find(TransferScenario.Tenant, "uat-project", "connection", "target")
            )!;
            db.Add(
                TransferScenario.Tenant,
                "uat-project",
                "connection",
                "other-target",
                target.Data()
            );
            await db.SaveChangesAsync();
        });
        var other = BucketProfile();
        other["bucket_reference"] = "Different bucket";
        other["group_key"] = "AnotherGroupKey";
        await x.Ok(
            await x.Client.PostAsJsonAsync(TransferScenario.Root + "/profiles/other-target", other)
        );
        var context = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
        Assert.Equal(2, context!["upload_profiles"]!.AsArray().Count);
        var run = await x.Preview(ProfiledBody(x));
        x.Vendor.WrongWorkflow = true;
        Assert.Equal("uploaded_needs_review", (await x.Ok(await x.Send(run))).S("status"));
        x.Vendor.WrongWorkflow = false;
        Assert.Equal("completed", (await x.Ok(await x.Send(run, recheck: true))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData("missing-number")]
    [InlineData("wrong-case")]
    [InlineData("unsupported-operation")]
    [InlineData("duplicate-routing")]
    public async Task Bucket_required_contract_cannot_be_bypassed_by_skipped_quality(
        string scenario
    )
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile()
            )
        );
        var body = ProfiledBody(x);
        if (scenario == "missing-number")
            body["metadata"]!.AsObject().Remove("DRAWING_NUM");
        if (scenario == "wrong-case")
        {
            body["metadata"]!.AsObject().Remove("DRAWING_NUM");
            body["metadata"]!["drawing_num"] = "UAT-123";
        }
        if (scenario == "unsupported-operation")
            body["operation"] = "Revise";
        if (scenario == "duplicate-routing")
            body["metadata"]!["FlagFromMeridian"] = "Revise";
        var response = await x.Client.PostAsJsonAsync(TransferScenario.Root + "/preview", body);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Bucket_profile_edits_invalidate_copy_previews_and_require_current_version()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var first = await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile()
            )
        );
        var run = await x.Preview(ProfiledBody(x));
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await x.Client.PostAsJsonAsync(
                    TransferScenario.Root + "/profiles/target",
                    BucketProfile()
                )
            ).StatusCode
        );
        await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile(first.N("version"))
            )
        );
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Bucket_profiles_are_project_scoped_and_viewers_cannot_save()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        using var viewer = await User(x, "viewer");
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await viewer.PostAsJsonAsync(
                    TransferScenario.Root + "/profiles/target",
                    BucketProfile()
                )
            ).StatusCode
        );
        Assert.False(
            (
                await x.Client.PostAsJsonAsync(
                    "/api/projects/other/transfers/profiles/target",
                    BucketProfile()
                )
            ).IsSuccessStatusCode
        );
        await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile()
            )
        );
        var context = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
        Assert.Single(context!["upload_profiles"]!.AsArray());
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Changed_bucket_scope_requires_profile_review_again()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Ok(
            await x.Client.PostAsJsonAsync(
                TransferScenario.Root + "/profiles/target",
                BucketProfile()
            )
        );
        await x.Db(async db =>
        {
            var c = (
                await db.Find(TransferScenario.Tenant, "uat-project", "connection", "target")
            )!;
            var d = c.Data();
            d["configuration"]!["evidence_note"] = "Changed bucket scope";
            db.Change(c, d);
            await db.SaveChangesAsync();
        });
        var response = await x.Client.PostAsJsonAsync(
            TransferScenario.Root + "/preview",
            ProfiledBody(x)
        );
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Lost_upload_response_is_reconciled_without_a_second_upload_or_overwriting_its_receipt()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var first = await x.Preview();
        var second = await x.Preview();
        x.Vendor.LostUploadResponse = true;
        Assert.Equal("uncertain", (await x.Ok(await x.Send(first))).S("status"));
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(first)).StatusCode);
        Assert.Equal("blocked_previous", (await x.Ok(await x.Send(second))).S("status"));
        await x.Db(async db =>
            Assert.Equal(
                "uncertain",
                Assert
                    .Single(
                        await db.List(TransferScenario.Tenant, "uat-project", "transfer-receipt")
                    )
                    .Data()
                    .S("status")
            )
        );
        Assert.Equal("completed", (await x.Ok(await x.Send(first, recheck: true))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Group_failure_resumes_only_groups_and_readback()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview(x.Body("group_map"));
        x.Vendor.FailGroups = true;
        Assert.Equal("uploaded_needs_review", (await x.Ok(await x.Send(run))).S("status"));
        x.Vendor.FailGroups = false;
        Assert.Equal("completed", (await x.Ok(await x.Send(run, recheck: true))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal(2, x.Vendor.Assignments);
    }

    [Fact]
    public async Task Invalid_source_and_disabled_execution_send_no_upload()
    {
        await using var x = new TransferScenario(false);
        await x.Initialise();
        var run = await x.Preview();
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("url")]
    [InlineData("connection")]
    [InlineData("confirmation")]
    [InlineData("digest")]
    public async Task Stale_or_unconfirmed_preparation_never_uploads(string change)
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        if (change == "version")
            x.Vendor.ChangedVersion = true;
        if (change == "url")
            x.Vendor.BadStorage = true;
        if (change == "connection")
            x.Vendor.DuringDownload = () =>
                x.Db(async db =>
                {
                    var r = (
                        await db.Find(
                            TransferScenario.Tenant,
                            "uat-project",
                            "connection",
                            "target"
                        )
                    )!;
                    db.Change(r, r.Data());
                    await db.SaveChangesAsync();
                });
        if (change == "digest")
            run["items"]![0]!["preview_digest"] = "changed";
        var response = await x.Send(run, confirmed: change != "confirmation");
        if (response.IsSuccessStatusCode)
            Assert.Equal("failed", (await x.Ok(response)).S("status"));
        else
            Assert.Contains(
                response.StatusCode,
                new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }
            );
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Duplicate_hash_in_destination_skips_upload_and_bad_readback_never_marks_success()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.Duplicate = true;
        Assert.Equal("skipped", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(0, x.Vendor.Uploads);
        var fresh = await x.Preview();
        x.Vendor.Duplicate = false;
        x.Vendor.BadReadback = true;
        Assert.Equal("uploaded_needs_review", (await x.Ok(await x.Send(fresh))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal(
            "uploaded_needs_review",
            (await x.Ok(await x.Send(fresh, recheck: true))).S("status")
        );
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Validation_blocks_missing_required_values_but_explicit_skip_can_copy()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Db(async db =>
        {
            var a = (
                await db.Find(TransferScenario.Tenant, "uat-project", "connection", "source")
            )!;
            db.Add(
                TransferScenario.Tenant,
                "uat-project",
                "mapping",
                "map",
                new()
                {
                    ["source"] = new JsonObject
                    {
                        ["id"] = "source",
                        ["scope"] = a.Data()["configuration"]!.DeepClone(),
                    },
                    ["target"] = new JsonObject { ["id"] = "target" },
                    ["rules"] = new JsonArray(
                        new JsonObject
                        {
                            ["source_field"] = "missing",
                            ["target_field"] = "metadata.Required",
                            ["required"] = true,
                            ["transform"] = "copy",
                        }
                    ),
                }
            );
            await db.SaveChangesAsync();
        });
        var body = x.Body();
        body["mapping_id"] = "map";
        var blocked = await x.Preview(body);
        Assert.Equal("blocked", blocked["items"]![0].S("status"));
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(blocked)).StatusCode);
        body["quality_mode"] = "skip";
        var skip = await x.Preview(body);
        Assert.Equal("completed", (await x.Ok(await x.Send(skip))).S("status"));
    }

    [Fact]
    public async Task Transfer_profiles_expose_scope_mismatch_and_reject_before_upload()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Db(async db =>
        {
            db.Add(
                TransferScenario.Tenant,
                "uat-project",
                "mapping",
                "old-scope",
                new()
                {
                    ["name"] = "Previous folder",
                    ["source"] = new JsonObject
                    {
                        ["id"] = "source",
                        ["scope"] = new JsonObject { ["folder_id"] = "old-folder" },
                    },
                    ["target"] = new JsonObject { ["id"] = "target" },
                    ["rules"] = new JsonArray(),
                }
            );
            await db.SaveChangesAsync();
        });
        var context = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
        Assert.False(context!["mappings"]![0]!["source_scope_matches"]!.GetValue<bool>());
        var body = x.Body();
        body["mapping_id"] = "old-scope";
        var result = await x.Client.PostAsJsonAsync(TransferScenario.Root + "/preview", body);
        Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
        Assert.Contains(
            "different Autodesk source scope",
            await result.Content.ReadAsStringAsync()
        );
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Source_loading_is_bounded_to_saved_scope_and_history_contains_no_signed_links_or_secrets()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var sample = await x.Ok(
            await x.Client.PostAsJsonAsync(TransferScenario.Root + "/sources/source", new { })
        );
        Assert.Single(sample["files"]!.AsArray());
        var run = await x.Preview();
        await x.Ok(await x.Send(run));
        var history = await x.Client.GetStringAsync(TransferScenario.Root);
        Assert.DoesNotContain("X-Amz-Signature", history);
        Assert.DoesNotContain("aps-fixture-token", history);
        Assert.DoesNotContain("redeye-fixture-key", history);
    }

    [Theory]
    [InlineData("http://bucket.s3.amazonaws.com/file?X-Amz-Signature=x")]
    [InlineData("https://localhost/file?X-Amz-Signature=x")]
    [InlineData("https://bucket.s3.amazonaws.com.attacker.test/file?X-Amz-Signature=x")]
    [InlineData("https://user:password@bucket.s3.amazonaws.com/file?X-Amz-Signature=x")]
    public void Signed_storage_gate_rejects_unapproved_urls(string url) =>
        Assert.Throws<ApiException>(() => TransferVendor.StorageUrl(url));

    async Task<HttpClient> User(TransferScenario x, string role)
    {
        const string user = "44444444-4444-4444-4444-444444444444";
        await x.Db(async db =>
        {
            db.Add(
                TransferScenario.Tenant,
                "",
                "member",
                user,
                new() { ["role"] = role, ["projects"] = new JsonArray("uat-project") }
            );
            await db.SaveChangesAsync();
        });
        var c = x.Host.CreateClient(
            new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false }
        );
        c.DefaultRequestHeaders.Add("Test-Object", user);
        await c.GetAsync("/api/workspace");
        var session = await c.GetFromJsonAsync<JsonObject>("/api/session");
        c.DefaultRequestHeaders.Add("X-ORBIT-CSRF", session!.S("csrf_token"));
        return c;
    }

    [Fact]
    public async Task Viewer_project_and_csrf_boundaries_reject_unsafe_requests()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        using var viewer = await User(x, "viewer");
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(TransferScenario.Root)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await viewer.PostAsJsonAsync(TransferScenario.Root + "/preview", x.Body())).StatusCode
        );
        var item = run["items"]![0]!;
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await viewer.PostAsJsonAsync(
                    TransferScenario.Root
                        + "/"
                        + run.S("id")
                        + "/items/"
                        + item.S("id")
                        + "/execute",
                    new { confirmed = true, preview_digest = item.S("preview_digest") }
                )
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await x.Client.GetAsync("/api/projects/missing-project/transfers")).StatusCode
        );
        x.Client.DefaultRequestHeaders.Remove("X-ORBIT-CSRF");
        Assert.Equal(HttpStatusCode.BadRequest, (await x.Send(run)).StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Role_revoked_after_upload_stops_group_assignment_and_retains_recheckable_result()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview(x.Body("group_map"));
        using var owner = await User(x, "owner");
        x.Vendor.DuringUpload = () =>
            x.Db(async db =>
            {
                var r = (
                    await db.Find(
                        TransferScenario.Tenant,
                        "",
                        "member",
                        "44444444-4444-4444-4444-444444444444"
                    )
                )!;
                var d = r.Data();
                d["role"] = "viewer";
                db.Change(r, d);
                await db.SaveChangesAsync();
            });
        var item = run["items"]![0]!;
        var result = await x.Ok(
            await owner.PostAsJsonAsync(
                TransferScenario.Root + "/" + run.S("id") + "/items/" + item.S("id") + "/execute",
                new { confirmed = true, preview_digest = item.S("preview_digest") }
            )
        );
        Assert.Equal("uploaded_needs_review", result.S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal(0, x.Vendor.Assignments);
        // An authorised owner can reconcile the completed upload without its source preview remaining fresh.
        await x.Db(async db =>
        {
            var r = (
                await db.Find(TransferScenario.Tenant, "uat-project", "transfer", run.S("id"))
            )!;
            var d = r.Data();
            d["expires"] = 1;
            db.Change(r, d);
            await db.SaveChangesAsync();
        });
        Assert.Equal("completed", (await x.Ok(await x.Send(run, recheck: true))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Concurrent_execution_of_one_item_sends_one_upload()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        x.Vendor.DuringDownload = async () =>
        {
            entered.SetResult();
            await release.Task;
        };
        var first = x.Send(run);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
        release.SetResult();
        Assert.Equal("completed", (await x.Ok(await first)).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Destination_hash_mismatch_stops_group_mutation_and_never_reuploads()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview(x.Body("group_map"));
        x.Vendor.BadReadback = true;
        Assert.Equal("uploaded_needs_review", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(0, x.Vendor.Assignments);
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData("https://bucket.s3.us-east-1.amazonaws.com/file?X-Amz-Signature=fixture")]
    [InlineData("https://account123.blob.core.windows.net/container/file?sig=fixture")]
    [InlineData("https://bucket.storage.googleapis.com/file?X-Goog-Signature=fixture")]
    public void Supported_signed_cloud_storage_contracts_are_accepted(string value) =>
        Assert.Equal(value, TransferVendor.StorageUrl(value).AbsoluteUri);

    [Fact]
    public async Task Oversized_download_does_not_upload_and_reservation_is_durable_before_upload()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.OversizedSource = true;
        Assert.Equal("failed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(0, x.Vendor.Uploads);
        x.Vendor.OversizedSource = false;
        x.Vendor.DuringUpload = () =>
            x.Db(async db =>
            {
                Assert.Equal(
                    "reserved",
                    Assert
                        .Single(
                            await db.List(
                                TransferScenario.Tenant,
                                "uat-project",
                                "transfer-receipt"
                            )
                        )
                        .Data()
                        .S("status")
                );
                Assert.Equal(
                    "in_progress",
                    (
                        await db.Find(
                            TransferScenario.Tenant,
                            "uat-project",
                            "transfer",
                            run.S("id")
                        )
                    )!.Data()["items"]!
                        [0]
                        .S("status")
                );
            });
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unexpected_errors_are_recorded_as_json_with_stage_and_no_unsafe_retry(
        bool afterUpload
    )
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        Func<Task> fail = () =>
            throw new InvalidOperationException("private diagnostic payload must not be exposed");
        if (afterUpload)
            x.Vendor.DuringUpload = fail;
        else
            x.Vendor.DuringDownload = fail;
        var row = await x.Ok(await x.Send(run));
        Assert.Equal(afterUpload ? "uncertain" : "failed", row.S("status"));
        Assert.Equal(afterUpload ? "RedEye upload" : "source download", row.S("phase"));
        Assert.NotEmpty(row.S("reference"));
        Assert.DoesNotContain("private diagnostic", row.ToJsonString());
        Assert.Equal(afterUpload ? 1 : 0, x.Vendor.Uploads);
        if (afterUpload)
            Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
    }

    [Fact]
    public async Task History_identifies_an_active_request_without_starting_another_copy()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        x.Vendor.DuringDownload = async () =>
        {
            entered.SetResult();
            await release.Task;
        };
        var copy = x.Send(run);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            var history = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
            Assert.True(history!["runs"]![0].B("active"));
        }
        finally
        {
            release.SetResult();
        }
        Assert.Equal("completed", (await x.Ok(await copy)).S("status"));
        var completed = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
        Assert.False(completed!["runs"]![0].B("active"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Unexpected_preflight_error_returns_json_not_an_empty_production_response()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.InventoryCrash = true;
        var response = await x.Send(run);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var error = Assert.IsType<JsonObject>(
            await response.Content.ReadFromJsonAsync<JsonObject>()
        );
        Assert.NotEmpty(error.S("reference"));
        Assert.Contains("Refresh transfer history", error.S("detail"));
        Assert.DoesNotContain("private infrastructure", error.ToJsonString());
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"items\":null}")]
    [InlineData("{\"Items\":[]}")]
    [InlineData("{\"items\":[]}")]
    [InlineData("[]")]
    public async Task Empty_duplicate_result_variants_allow_one_verified_upload(string response)
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.DuplicateResponse = response;
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData("{\"error\":\"private vendor message\"}")]
    [InlineData("{\"items\":[],\"error\":\"private vendor message\"}")]
    [InlineData("{\"items\":false}")]
    [InlineData("{\"hashes\":[]}")]
    [InlineData("{\"items\":[\"private unexpected hash\"]}")]
    [InlineData("{\"items\":[123]}")]
    public async Task Ambiguous_duplicate_results_stop_before_upload_and_report_only_shape(
        string response
    )
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.DuplicateResponse = response;
        var result = await x.Ok(await x.Send(run));
        Assert.Equal("failed", result.S("status"));
        Assert.Equal("destination duplicate check", result.S("phase"));
        Assert.Contains("Response shape:", result.S("message"));
        Assert.DoesNotContain("private", result.S("message"));
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public void Existing_hashes_are_recognised_in_both_envelopes_and_letter_cases()
    {
        var sha = new string('a', 64);
        var md5 = new string('b', 32);
        Assert.True(TransferVendor.ExistingHashes(new JsonArray(sha.ToUpperInvariant()), sha, md5));
        Assert.True(
            TransferVendor.ExistingHashes(
                new JsonObject { ["items"] = new JsonArray(md5.ToUpperInvariant()) },
                sha,
                md5
            )
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Upload_rule_group_and_workflow_are_reviewed_sent_and_verified(
        bool wrongWorkflow
    )
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var body = x.Body();
        body["workflow"] = "Issued Information";
        body["route_group"] = true;
        body["group_id"] = 7;
        var run = await x.Preview(body);
        var metadata = run["items"]![0]!["payload"]!["metadata"]!.AsArray();
        Assert.Contains(metadata, m =>
            m.S("name") == "TARGET_GROUP" && m!["value"]![0]!.ToString() == "Civil drawings"
        );
        Assert.Contains(metadata, m =>
            m.S("name") == "WORKFLOW" && m!["value"]![0]!.ToString() == "Issued Information"
        );
        x.Vendor.WrongWorkflow = wrongWorkflow;
        var result = await x.Ok(await x.Send(run));
        Assert.Equal(wrongWorkflow ? "uploaded_needs_review" : "completed", result.S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Contains(x.Vendor.Payload!["metadata"]!.AsArray(), m => m.S("name") == "WORKFLOW");
    }

    [Fact]
    public async Task Routing_selectors_cannot_silently_replace_a_mapped_or_constant_upload_key()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var body = x.Body();
        body["workflow"] = "Issued Information";
        body["metadata"]!["WORKFLOW"] = "Conflicting value";
        var response = await x.Client.PostAsJsonAsync(TransferScenario.Root + "/preview", body);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(0, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Number_and_title_upload_keys_are_verified_as_core_artefact_values()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var body = x.Body();
        body["route_identity"] = true;
        body["metadata"]!["DRAWING_NUM"] = "D-001";
        body["metadata"]!["DRAWING_TITLE"] = "Plan";
        var run = await x.Preview(body);
        Assert.Equal("D-001", run["items"]![0]!["identity"].S("number"));
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Mapped_document_number_and_title_are_translated_to_explicit_upload_rule_keys()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        await x.Db(async db =>
        {
            var source = (
                await db.Find(TransferScenario.Tenant, "uat-project", "connection", "source")
            )!;
            db.Add(
                TransferScenario.Tenant,
                "uat-project",
                "mapping",
                "identity-map",
                new()
                {
                    ["source"] = new JsonObject
                    {
                        ["id"] = "source",
                        ["scope"] = source.Data()["configuration"]!.DeepClone(),
                    },
                    ["target"] = new JsonObject { ["id"] = "target" },
                    ["rules"] = new JsonArray(
                        new JsonObject
                        {
                            ["source_field"] = "attributes.displayName",
                            ["target_field"] = "number",
                            ["transform"] = "filename_stem",
                        },
                        new JsonObject
                        {
                            ["source_field"] = "attributes.description",
                            ["target_field"] = "title",
                            ["transform"] = "copy",
                        }
                    ),
                }
            );
            await db.SaveChangesAsync();
        });
        var body = x.Body();
        body["mapping_id"] = "identity-map";
        body["route_identity"] = true;
        var run = await x.Preview(body);
        Assert.Equal("Plan", run["items"]![0]!["identity"].S("number"));
        Assert.Equal("Civil", run["items"]![0]!["identity"].S("title"));
        Assert.Equal("completed", (await x.Ok(await x.Send(run))).S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Theory]
    [InlineData(
        "{\"detail\":\"Workflow invalid redeye-fixture-key\"}",
        "application/json",
        "Workflow invalid"
    )]
    [InlineData(
        "{\"errors\":{\"workflow\":[\"Workflow invalid redeye-fixture-key\"]}}",
        "application/json",
        "Workflow invalid"
    )]
    [InlineData(
        "[\"Workflow invalid redeye-fixture-key\"]",
        "application/json",
        "Workflow invalid"
    )]
    [InlineData("Workflow invalid redeye-fixture-key", "text/plain", "Workflow invalid")]
    [InlineData("<html>private-rejection-body</html>", "text/html", "unrecognised body")]
    [InlineData("{}", "application/json", "JSON object")]
    [InlineData("", "application/json", "empty body")]
    public async Task Upload_rejections_explain_supported_formats_without_exposing_credentials_or_html(
        string body,
        string contentType,
        string expected
    )
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.RejectUploadStatus = 400;
        x.Vendor.RejectionBody = body;
        x.Vendor.RejectionContentType = contentType;
        var result = await x.Ok(await x.Send(run));
        Assert.Equal("uncertain", result.S("status"));
        Assert.Contains(expected, result.S("message"));
        Assert.DoesNotContain("redeye-fixture-key", result.S("message"));
        Assert.DoesNotContain("private-rejection-body", result.S("message"));
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Http400_details_are_redacted_and_reviewed_absence_can_release_only_its_owned_receipt()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.RejectUploadStatus = 400;
        var rejected = await x.Ok(await x.Send(run));
        Assert.Equal("uncertain", rejected.S("status"));
        Assert.Equal(400, rejected.N("vendor_http_status"));
        Assert.Contains("Missing DRAWING_NUM", rejected.S("message"));
        Assert.DoesNotContain("redeye-fixture-key", rejected.S("message"));
        Assert.DoesNotContain("https://", rejected.S("message"));
        var item = run["items"]![0]!;
        var release =
            TransferScenario.Root
            + "/"
            + run.S("id")
            + "/items/"
            + item.S("id")
            + "/resolve-rejection";
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await x.Client.PostAsJsonAsync(release, new { confirmed_absent = false })).StatusCode
        );
        x.Vendor.Duplicate = true;
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await x.Client.PostAsJsonAsync(release, new { confirmed_absent = true })).StatusCode
        );
        x.Vendor.Duplicate = false;
        var resolved = await x.Ok(
            await x.Client.PostAsJsonAsync(release, new { confirmed_absent = true })
        );
        Assert.Equal("rejected_resolved", resolved["items"]![0].S("status"));
        Assert.Equal(1, x.Vendor.Uploads);
        Assert.Equal(HttpStatusCode.Conflict, (await x.Send(run)).StatusCode);
        var next = await x.Preview();
        x.Vendor.RejectUploadStatus = 0;
        Assert.Equal("completed", (await x.Ok(await x.Send(next))).S("status"));
        Assert.Equal(2, x.Vendor.Uploads);
        await x.Db(async db =>
        {
            var receipt = Assert.Single(
                await db.List(TransferScenario.Tenant, "uat-project", "transfer-receipt")
            );
            Assert.Equal("completed", receipt.Data().S("status"));
            Assert.Equal(next.S("id"), receipt.Data().S("transfer"));
        });
    }

    [Theory]
    [InlineData(403)]
    [InlineData(500)]
    public async Task Other_vendor_errors_cannot_use_the_http400_absence_release(int status)
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.RejectUploadStatus = status;
        await x.Ok(await x.Send(run));
        var path =
            TransferScenario.Root
            + "/"
            + run.S("id")
            + "/items/"
            + run["items"]![0].S("id")
            + "/resolve-rejection";
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await x.Client.PostAsJsonAsync(path, new { confirmed_absent = true })).StatusCode
        );
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Prior_blocker_navigation_is_scoped_and_does_not_upload()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var first = await x.Preview();
        var second = await x.Preview();
        x.Vendor.RejectUploadStatus = 400;
        await x.Ok(await x.Send(first));
        var blocked = await x.Ok(await x.Send(second));
        Assert.Equal("blocked_previous", blocked.S("status"));
        Assert.Equal(first.S("id"), blocked.S("prior_transfer"));
        var earlier = await x.Ok(
            await x.Client.GetAsync(
                TransferScenario.Root
                    + "/"
                    + second.S("id")
                    + "/items/"
                    + second["items"]![0].S("id")
                    + "/earlier"
            )
        );
        Assert.Equal(first.S("id"), earlier.S("id"));
        Assert.True(earlier["items"]![0].B("can_resolve_rejection"));
        Assert.Equal(1, x.Vendor.Uploads);
        using var viewer = await User(x, "viewer");
        var path =
            TransferScenario.Root
            + "/"
            + first.S("id")
            + "/items/"
            + first["items"]![0].S("id")
            + "/resolve-rejection";
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await viewer.PostAsJsonAsync(path, new { confirmed_absent = true })).StatusCode
        );
    }

    [Fact]
    public async Task A_returned_artefact_id_prevents_absence_release_even_with_http400()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.RejectUploadStatus = 400;
        x.Vendor.RejectWithArtefact = true;
        var result = await x.Ok(await x.Send(run));
        Assert.Equal("uploaded_needs_review", result.S("status"));
        Assert.Equal(777, result.N("artefact_id"));
        var path =
            TransferScenario.Root
            + "/"
            + run.S("id")
            + "/items/"
            + run["items"]![0].S("id")
            + "/resolve-rejection";
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await x.Client.PostAsJsonAsync(path, new { confirmed_absent = true })).StatusCode
        );
        Assert.Equal(1, x.Vendor.Uploads);
    }

    [Fact]
    public async Task Legacy_http400_records_are_reviewable_without_releasing_timeouts()
    {
        await using var x = new TransferScenario();
        await x.Initialise();
        var run = await x.Preview();
        x.Vendor.RejectUploadStatus = 400;
        await x.Ok(await x.Send(run));
        await x.Db(async db =>
        {
            var r = (
                await db.Find(TransferScenario.Tenant, "uat-project", "transfer", run.S("id"))
            )!;
            var d = r.Data();
            var item = d["items"]![0]!.AsObject();
            item.Remove("vendor_http_status");
            item["message"] = "RedEye returned HTTP 400. Inspect transfer history before retrying.";
            d["expires"] = 1;
            db.Change(r, d);
            await db.SaveChangesAsync();
        });
        var history = await x.Client.GetFromJsonAsync<JsonObject>(TransferScenario.Root);
        Assert.True(history!["runs"]![0]!["items"]![0].B("can_resolve_rejection"));
        var path =
            TransferScenario.Root
            + "/"
            + run.S("id")
            + "/items/"
            + run["items"]![0].S("id")
            + "/resolve-rejection";
        Assert.Equal(
            HttpStatusCode.OK,
            (await x.Client.PostAsJsonAsync(path, new { confirmed_absent = true })).StatusCode
        );
        Assert.Equal(1, x.Vendor.Uploads);
    }
}
