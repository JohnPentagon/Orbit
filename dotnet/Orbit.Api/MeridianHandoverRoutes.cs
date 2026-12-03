using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Orbit.Api;

/// <summary>Read-only RedEye export for manual Meridian PowerWeb handover; never writes to Meridian.</summary>
public static class MeridianHandoverRoutes
{
    const string Kind = "meridian-handover-preview";
    const string DownloadContract = "Latest approved native file reported by RedEye at download time. The RedEye download API does not identify the revision.";
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    static string FileName(string value, string secret)
    {
        if (
            !Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9 ._-]{0,119}\.(pdf|dwg)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            || Regex.IsMatch(value, @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])[ .]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            || secret.Length > 0 && value.Contains(secret, StringComparison.Ordinal)
        )
            throw new ApiException(422, "Enter a safe file name ending in .pdf or .dwg.");
        return value;
    }

    static string Metadata(string text, string secret)
    {
        if (
            text.Length > 500
            || text.Any(char.IsControl)
            || text.Contains("://", StringComparison.Ordinal)
            || text.Contains("X-Amz-Signature", StringComparison.OrdinalIgnoreCase)
            || text.Contains("X-Goog-Signature", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)
            || secret.Length > 0 && text.Contains(secret, StringComparison.Ordinal)
        )
            return "";
        return text;
    }

    static async Task<Actor> Authorize(HttpContext ctx, OrbitDb db, IConfiguration cfg, string project)
    {
        var who = await Actor.Resolve(ctx, db, cfg);
        who.Permit("connection");
        who.Permit("run");
        await who.Project(db, project);
        if (!cfg.GetValue<bool>("Orbit:EnableFileTransfers"))
            throw new ApiException(403, "File transfers are disabled.");
        return who;
    }

    static async Task<JsonObject> Inspect(ConnectorService reader, Record source, long id, CancellationToken ct)
    {
        var origin = TransferVendor.Root(source, reader);
        if (await reader.Get(new Uri(origin + "/api/v1/artefacts/" + id), source, ct) is not JsonObject doc
            || doc.N("id") != id
            || doc["revisions"] is not JsonArray revisions
            || revisions.Count is < 1 or > 1000
            || revisions.Any(r => r is not JsonObject || r.N("id") <= 0 || r.S("status").Length == 0)
            || revisions.Select(r => r!.N("id")).Distinct().Count() != revisions.Count)
            throw new ApiException(409, "RedEye did not return supported revision evidence for this artefact.");

        // We cannot infer which historical revision the signed URL names. Guard the whole set
        // of revision IDs/states and rely only on the vendor's latest-approved native endpoint.
        var secret = reader.Secret(source);
        var clean = new JsonObject
        {
            ["artefact_id"] = id,
            ["number"] = Metadata(doc.S("number"), secret),
            ["title"] = Metadata(doc.S("title"), secret),
            ["type"] = Metadata(doc.S("type"), secret),
        };
        var guard = new JsonObject
        {
            ["identity"] = clean.DeepClone(),
            ["modified"] = doc.S("modified"),
            ["state"] = doc["state"]?.DeepClone(),
            ["revisions"] = new JsonArray(revisions.OfType<JsonObject>().OrderBy(r => r.N("id")).Select(r => (JsonNode)new JsonObject
            {
                ["id"] = r.N("id"),
                ["version"] = r["version"]?.DeepClone(),
                ["status"] = r.S("status"),
                ["timestamp"] = r.S("timestamp"),
            }).ToArray()),
        };
        clean["evidence"] = RedEyeRoutes.Digest(guard);
        return clean;
    }

    static async Task<(JsonObject Details, byte[] Bytes, string Hash)> Fetch(
        ConnectorService reader, IHttpClientFactory factory, Record source, long id, string file, CancellationToken ct
    )
    {
        var before = await Inspect(reader, source, id, ct);
        var origin = TransferVendor.Root(source, reader);
        if (await reader.Get(new Uri(origin + "/api/v1/artefacts/" + id + "/download"), source, ct) is not JsonObject link
            || link.N("id") != id)
            throw new ApiException(409, "RedEye did not identify the selected artefact in its native-file response.");
        using var request = new HttpRequestMessage(HttpMethod.Get, TransferVendor.StorageUrl(link.Required("url", 12000)));
        using var response = await factory.CreateClient("transfer").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentRange != null)
            throw new ApiException(502, "RedEye did not return a complete original file.");
        var bytes = await TransferVendor.Limited(response.Content, TransferVendor.MaxBytes, ct);
        if (response.Content.Headers.ContentLength is long length && length != bytes.LongLength)
            throw new ApiException(502, "RedEye returned an incomplete original file.");

        bool looksLikeDwg = bytes.Length >= 6
            && bytes.AsSpan().StartsWith("AC10"u8)
            && bytes[4] is >= (byte)'0' and <= (byte)'9'
            && bytes[5] is >= (byte)'0' and <= (byte)'9';
        if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? !bytes.AsSpan().StartsWith("%PDF-"u8)
                : !looksLikeDwg)
            throw new ApiException(422, "The native file does not match the selected PDF or DWG filename.");

        var after = await Inspect(reader, source, id, ct);
        if (before.S("evidence") != after.S("evidence"))
            throw new ApiException(409, "RedEye changed during the download. Prepare a fresh preview.");
        return (after, bytes, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    static async Task<(Actor Who, Record Source)> Fresh(
        HttpContext ctx, OrbitDb db, IConfiguration cfg, string project, string source, long generation, Actor who
    )
    {
        db.ChangeTracker.Clear();
        var current = await Authorize(ctx, db, cfg, project);
        if (current.Id != who.Id || current.Tenant != who.Tenant)
            throw new ApiException(403, "The handover operator changed.");
        var active = await ConnectionRoutes.Scoped(db, current, project, source);
        if (active.Version != generation)
            throw new ApiException(409, "The RedEye connection changed. Prepare a fresh preview.");
        return (current, active);
    }

    static JsonObject PreviewResponse(JsonObject data)
    {
        var result = data.Copy();
        result.Remove("source");
        result.Remove("generation");
        result.Remove("evidence");
        return result;
    }

    static async Task<IResult> Preview(
        string project, JsonObject body, HttpContext ctx, OrbitDb db, IConfiguration cfg,
        ConnectorService reader, IHttpClientFactory factory
    )
    {
        var who = await Authorize(ctx, db, cfg, project);
        var source = await ConnectionRoutes.Scoped(db, who, project, body.Required("source_id", 150));
        var id = body.N("artefact_id");
        if (id <= 0 || id > 9007199254740991)
            throw new ApiException(422, "Enter a positive RedEye artefact ID.");
        TransferVendor.Root(source, reader);
        var filename = FileName(body.Required("file_name", 125), reader.Secret(source));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(150));
        var fetched = await Fetch(reader, factory, source, id, filename, deadline.Token);
        var (current, active) = await Fresh(ctx, db, cfg, project, source.Id, source.Version, who);
        var data = fetched.Details;
        data["id"] = Guid.NewGuid().ToString("N");
        data["source"] = active.Id;
        data["generation"] = active.Version;
        data["file_name"] = filename;
        data["size"] = fetched.Bytes.LongLength;
        data["sha256"] = fetched.Hash;
        data["expires"] = Now + 15 * 60;
        data["native_basis"] = DownloadContract;
        var previous = await db.Find(current.Tenant, project, Kind, current.Id);
        if (previous == null)
            db.Add(current.Tenant, project, Kind, current.Id, data);
        else
            db.Change(previous, data);
        try
        {
            await db.SaveChangesAsync(ctx.RequestAborted);
        }
        catch (DbUpdateException)
        {
            throw new ApiException(409, "The handover preview changed. Prepare a fresh one.");
        }
        ctx.Response.Headers.CacheControl = "no-store";
        return Results.Ok(PreviewResponse(data));
    }

    static async Task<IResult> Download(
        string project, string preview, JsonObject body, HttpContext ctx, OrbitDb db, IConfiguration cfg,
        ConnectorService reader, IHttpClientFactory factory
    )
    {
        var who = await Authorize(ctx, db, cfg, project);
        if (!body.B("confirmed"))
            throw new ApiException(422, "Confirm the reviewed file before downloading the ZIP.");
        var record = await db.Find(who.Tenant, project, Kind, who.Id);
        var data = record?.Data();
        if (data == null || data.S("id") != preview || data.N("expires") <= Now)
            throw new ApiException(409, "The handover preview expired or changed. Prepare a fresh one.");
        var source = await ConnectionRoutes.Scoped(db, who, project, data.Required("source", 150));
        if (source.Version != data.N("generation"))
            throw new ApiException(409, "The RedEye connection changed. Prepare a fresh preview.");
        var id = data.N("artefact_id");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(150));
        var fetched = await Fetch(reader, factory, source, id, data.Required("file_name"), deadline.Token);
        if (fetched.Hash != data.S("sha256") || fetched.Details.S("evidence") != data.S("evidence"))
            throw new ApiException(409, "The native file or RedEye revision evidence changed. Prepare a fresh preview.");
        var (current, _) = await Fresh(ctx, db, cfg, project, source.Id, source.Version, who);
        var latest = await db.Find(current.Tenant, project, Kind, current.Id);
        if (latest == null || latest.Data().S("id") != preview || data.N("expires") <= Now)
            throw new ApiException(409, "The handover preview expired or changed. Prepare a fresh one.");

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var file = zip.CreateEntry(data.Required("file_name"), CompressionLevel.NoCompression).Open())
                await file.WriteAsync(fetched.Bytes, deadline.Token);
            using var manifest = zip.CreateEntry("orbit-handover.json", CompressionLevel.Fastest).Open();
            var publicData = PreviewResponse(data);
            publicData.Remove("expires");
            publicData.Remove("id");
            publicData["schema_version"] = 1;
            publicData["source_platform"] = "RedEye";
            publicData["target_platform"] = "Meridian PowerWeb";
            publicData["mode"] = "manual_reviewed_import";
            publicData["created_utc"] = DateTimeOffset.UtcNow.ToString("O");
            publicData["instructions"] = "Extract the original and review it before manually importing into Meridian. This ZIP is not a Meridian Import Package and has not been uploaded to Meridian.";
            await JsonSerializer.SerializeAsync(manifest, publicData, cancellationToken: deadline.Token);
        }
        db.Audit(current, "meridian_handover.exported", project, preview);
        await db.SaveChangesAsync(ctx.RequestAborted);
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(output.ToArray(), "application/zip", $"Orbit-RedEye-{id}-Meridian.zip");
    }

    public static void Map(WebApplication app)
    {
        const string root = "/api/projects/{project}/meridian-handover";
        app.MapPost(root + "/preview", Preview);
        app.MapPost(root + "/{preview}/download", Download);
    }
}
