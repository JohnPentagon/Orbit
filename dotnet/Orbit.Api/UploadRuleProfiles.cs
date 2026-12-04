using System.Text.Json.Nodes;

namespace Orbit.Api;

// A reviewed data contract, never executable vendor script.
public static class UploadRuleProfiles
{
    public const string Kind = "upload-rule-profile";

    public static JsonObject Public(Record record)
    {
        var data = record.Data();
        data["id"] = record.Id;
        data["version"] = record.Version;
        return data;
    }

    public static JsonObject Validate(JsonObject body, Record connection)
    {
        string Text(string key, bool optional = false)
        {
            var value = body.S(key).Trim();
            if ((!optional && value.Length == 0) || value.Length > 200 || value.Any(char.IsControl))
                throw new ApiException(422, "Enter a valid " + key + " (up to 200 characters).");
            return value;
        }
        if (!body.B("reviewed"))
            throw new ApiException(
                422,
                "Confirm the profile matches this bucket's current upload rules."
            );
        var result = new JsonObject
        {
            ["name"] = Text("name"),
            ["bucket_reference"] = Text("bucket_reference"),
            ["number_key"] = Text("number_key"),
            ["title_key"] = Text("title_key"),
            ["group_key"] = Text("group_key", true),
            ["workflow_key"] = Text("workflow_key", true),
            ["operation_key"] = Text("operation_key", true),
            ["connection_scope"] = RedEyeRoutes.Digest(connection.Data()["configuration"]!),
            ["connection_generation"] = connection.Version,
            ["reviewed"] = true,
            ["expected_workflow_id"] = body.N("expected_workflow_id"),
        };
        if (body.N("expected_workflow_id") < 0)
            throw new ApiException(
                422,
                "Workflow ID must be a positive number or zero when not verified."
            );
        var keys = new[] { "number_key", "title_key", "group_key", "workflow_key", "operation_key" }
            .Select(k => result.S(k))
            .Where(k => k.Length > 0)
            .ToArray();
        if (keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != keys.Length)
            throw new ApiException(422, "Routing keys must be distinct, including letter case.");
        var required = body["required_keys"] as JsonArray ?? new();
        if (
            required.Count > 50
            || required.Any(k =>
                k is not JsonValue
                || k.ToString().Length is < 1 or > 200
                || k.ToString().Any(char.IsControl)
            )
        )
            throw new ApiException(422, "Use at most 50 non-empty required metadata keys.");
        result["required_keys"] = required.DeepClone();
        var operations = body["operations"] as JsonArray ?? new();
        if (operations.Count is < 1 or > 10)
            throw new ApiException(422, "Define 1–10 supported operations.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in operations)
        {
            var name = op.S("name");
            var value = op.S("value");
            if (
                name.Length is < 1 or > 100
                || value.Length > 200
                || name.Any(char.IsControl)
                || value.Any(char.IsControl)
                || !names.Add(name)
                || (result.S("operation_key").Length > 0 && value.Length == 0)
            )
                throw new ApiException(
                    422,
                    "Each operation needs a unique name and a valid rule value."
                );
        }
        result["operations"] = new JsonArray(
            operations
                .Select(o =>
                    (JsonNode)new JsonObject { ["name"] = o.S("name"), ["value"] = o.S("value") }
                )
                .ToArray()
        );
        return result;
    }

    public static void Map(WebApplication app)
    {
        app.MapPost(
            "/api/projects/{project}/transfers/profiles/{id}",
            async (
                string project,
                string id,
                JsonObject body,
                HttpContext ctx,
                OrbitDb db,
                IConfiguration cfg
            ) =>
            {
                var actor = await Actor.Resolve(ctx, db, cfg);
                actor.Permit("connection");
                var connection = await ConnectionRoutes.Scoped(db, actor, project, id);
                if (connection.Data().S("provider") != "redeye")
                    throw new ApiException(
                        422,
                        "Upload-rule profiles belong to RedEye connections."
                    );
                if (body.N("expected_connection_generation") != connection.Version)
                    throw new ApiException(
                        409,
                        "Connection changed while reviewing the upload profile. Refresh and review the current bucket connection."
                    );
                var record = await db.Find(actor.Tenant, project, Kind, id);
                if (body.N("expected_version") != (record?.Version ?? 0))
                    throw new ApiException(
                        409,
                        "Upload-rule profile changed. Refresh before saving."
                    );
                var data = Validate(body, connection);
                if (record == null)
                    record = db.Add(actor.Tenant, project, Kind, id, data);
                else
                    db.Change(record, data);
                db.Audit(actor, "transfer.upload_profile_saved", project, id);
                await db.SaveChangesAsync();
                return Results.Ok(Public(record));
            }
        );
    }
}
