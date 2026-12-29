using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LefteriaFc.Api.Crm;

/// <summary>Publish the same exact organization requirement enforced at runtime.</summary>
public sealed class FanFeedPlacementOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken token)
    {
        // ApiDescription retains the literal route constraint; the exported
        // OpenAPI path removes it. Normalize only this exact known parameter.
        var route = context.Description.RelativePath?.Split('?')[0].Trim('/')
            .Replace("{id:guid}", "{id}", StringComparison.Ordinal);
        if (route is not ("api/admin/marketing/fan-feed-placements" or "api/admin/marketing/fan-feed-placements/sources" or
            "api/admin/marketing/fan-feed-placements/mix" or "api/admin/marketing/fan-feed-placements/mix/publication" or
            "api/admin/marketing/fan-feed-placements/{id}" or "api/admin/marketing/fan-feed-placements/{id}/publication" or
            "api/admin/marketing/fan-feed-placements/{id}/image") || operation.Parameters is null) return Task.CompletedTask;
        foreach (var parameter in operation.Parameters.OfType<OpenApiParameter>().Where(p => p.Name == "organization_id"))
        {
            parameter.Required = true;
            parameter.Description = "One current authorized FC or Academy owner; no implicit/global advertising scope.";
            parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                Enum = [JsonValue.Create("lefteria_fc"), JsonValue.Create("lefteria_fc_academy")] };
        }
        return Task.CompletedTask;
    }
}
