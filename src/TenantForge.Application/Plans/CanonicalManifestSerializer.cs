using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TenantForge.Contracts.Plans;

namespace TenantForge.Application.Plans;

/// <summary>
/// Produces deterministic canonical JSON over the full plan manifest (Invariant I6).
/// </summary>
public static class CanonicalManifestSerializer
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowOutOfOrderMetadataProperties = true
    };

    public static string Serialize(PlanManifestDto manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var node = JsonSerializer.SerializeToNode(manifest, JsonOptions)
            ?? throw new InvalidOperationException("Failed to serialize plan manifest.");

        var canonicalNode = CanonicalizeNode(node)
            ?? throw new InvalidOperationException("Failed to canonicalize plan manifest.");
        return canonicalNode.ToJsonString(JsonOptions);
    }

    private static JsonNode? CanonicalizeNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var sorted = new JsonObject();
            foreach (var kvp in obj.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                sorted[kvp.Key] = CanonicalizeNode(kvp.Value?.DeepClone());
            }

            return sorted;
        }

        if (node is JsonArray arr)
        {
            var canonicalArr = new JsonArray();
            foreach (var item in arr)
            {
                canonicalArr.Add(CanonicalizeNode(item?.DeepClone()));
            }

            return canonicalArr;
        }

        return node?.DeepClone();
    }
}
