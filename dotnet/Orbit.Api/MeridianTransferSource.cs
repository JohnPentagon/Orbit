using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;

namespace Orbit.Api;

/// <summary>Reads native content only from an approved Meridian Enterprise Explorer connection.</summary>
internal static class MeridianTransferSource
{
    internal const string Coverage =
        "First 25 results in the saved Meridian Explorer view/filter. Only reported native originals are selectable. This is not a complete vault inventory.";

    internal static Uri Connection(ConnectorService reader, Record source)
    {
        var config = source.Data()["configuration"]!;
        if (config.S("auth_mode") == "windows_integrated")
            throw new ApiException(
                409,
                "Azure App Service cannot use your local Windows identity. Configure a supported service credential and private network route first."
            );
        if (
            !config.B("approved_test_access") || !config.B("vendor_settings_confirmed")
            || config.S("evidence_note").Length == 0 || source.Secret == null
        )
            throw new ApiException(409, "Confirm the Meridian connection and add its service credential.");
        return reader.Approved(config.Required("base_url"));
    }

    internal static async Task<JsonNode[]> List(ConnectorService reader, Record source, CancellationToken ct)
    {
        var root = Connection(reader, source);
        var config = source.Data()["configuration"]!;
        var path = "/api/GetDocuments.ashx?VIEWID=" + Uri.EscapeDataString(config.Required("view_id"))
            + "&DOCFILTER=" + Uri.EscapeDataString(config.S("filter_name"))
            + "&PAGEINDEX=0&PAGESIZE=25";
        if (config["property_names"] is JsonArray names && names.Count > 0)
            path += "&pn=" + Uri.EscapeDataString(string.Join("|", names.Select(n => n!.ToString())));
        var response = await reader.Get(new Uri(root.ToString().TrimEnd('/') + path), source, ct);
        if (response is not JsonObject obj || obj["Documents"] is not JsonArray docs)
            throw new ApiException(502, "Meridian Explorer did not return its documented document list.");
        return docs.Take(25).Select(doc => doc is JsonObject ? doc : throw new ApiException(
            502, "Meridian Explorer returned an invalid document."
        )).ToArray();
    }

    internal static JsonObject Resource(JsonNode doc, string secret)
    {
        var props = new JsonObject();
        foreach (var prop in doc["Properties"]?.AsArray() ?? new JsonArray())
        {
            if (prop is not JsonObject || prop["Value"] is JsonObject or JsonArray)
                throw new ApiException(502, "Unexpected Meridian property contract.");
            props[prop.Required("Name")] = prop["Value"]?.DeepClone();
        }
        var native = new JsonObject
        {
            ["document_id"] = doc.Required("GlobalID"),
            ["version_id"] = doc.Required("RevisionGlobalID"),
            ["name"] = doc.Required("Name"),
            ["revision"] = doc["RevisionNumber"]?.DeepClone(),
            ["properties"] = props,
        };
        return new()
        {
            ["id"] = native["document_id"]!.DeepClone(),
            ["label"] = native["name"]!.DeepClone(),
            ["kind"] = "document",
            ["fields"] = ConnectorService.Flatten(native, secret: secret),
        };
    }

    internal static (JsonObject Snapshot, Uri DownloadUrl) Resolve(
        ConnectorService reader, Record source, JsonNode doc
    )
    {
        var origin = Connection(reader, source);
        var view = source.Data()["configuration"]!.Required("view_id");
        var link = doc.S("DownloadUrlSource");
        if (link.Length == 0)
            throw new ApiException(409, "Meridian did not report a native file. It may be unpublished or the service credential may lack download permission.");
        if (
            link.Length > 2048 || link.Any(char.IsControl)
            || !Uri.TryCreate(link, UriKind.Absolute, out var download)
            || download.Scheme != Uri.UriSchemeHttps || download.UserInfo.Length != 0 || download.Fragment.Length != 0
            || !download.GetLeftPart(UriPartial.Authority).Equals(origin.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
            || !download.AbsolutePath.Equals("/bcenterpriseex/download", StringComparison.OrdinalIgnoreCase)
        )
            throw new ApiException(409, "Meridian did not return a supported same-origin HTTPS native download link.");
        var args = QueryHelpers.ParseQuery(download.Query);
        if (
            args.Count != 3
            || !args.TryGetValue("ViewID", out var linkView) || linkView.Count != 1 || linkView[0] != view
            || !args.TryGetValue("RevID", out var revision) || revision.Count != 1
            || !long.TryParse(revision[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rev) || rev <= 0
            || !args.TryGetValue("CT", out var content) || content.Count != 1
            || !string.Equals(content[0], "RevisionContent", StringComparison.OrdinalIgnoreCase)
        )
            throw new ApiException(409, "Meridian did not return a revision-specific native link for the saved view.");
        var resource = Resource(doc, reader.Secret(source));
        // Pin the endpoint identity without persisting the vendor URL.
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(download.AbsoluteUri)));
        return (
            new JsonObject
            {
                ["version"] = doc.Required("RevisionGlobalID"),
                ["revision"] = doc.S("RevisionNumber"),
                ["storage"] = identity,
                ["name"] = TransferVendor.FileName(resource.Required("label")),
                ["size"] = 0,
                ["fields"] = resource["fields"]!.DeepClone(),
            },
            download
        );
    }

    internal static JsonNode Select(IEnumerable<JsonNode> docs, string id)
    {
        var matches = docs.Where(d => d.S("GlobalID") == id).Take(2).ToArray();
        if (matches.Length != 1)
            throw new ApiException(409, "The selected document is missing or ambiguous in the saved Meridian view/filter. Reload the list.");
        return matches[0];
    }
}
