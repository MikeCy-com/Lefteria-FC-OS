using System.Text.Json.Nodes;
using LefteriaFc.Api.PublicContent;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LefteriaFc.Api.Pos;

public sealed class AdminPosCatalogOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken token)
    {
        var route = context.Description.RelativePath?.Split('?')[0].Trim('/');
        if (route is not ("api/admin/pos/catalog" or "api/admin/pos/categories" or
            "api/admin/pos/categories/{id}" or
            "api/admin/pos/products" or "api/admin/pos/products/{id}" or
            "api/admin/pos/products/{id}/media") || operation.Parameters is null)
            return Task.CompletedTask;

        foreach (var parameter in operation.Parameters.OfType<OpenApiParameter>()
            .Where(item => item.Name == "organization_id"))
        {
            parameter.Required = true;
            parameter.Description = "Exact current admin-assigned POS catalog owner; no global or inferred owner.";
            parameter.Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = [JsonValue.Create("lefteria_fc"), JsonValue.Create("lefteria_fc_academy")]
            };
        }
        if (route == "api/admin/pos/products/{id}/media" && context.Description.HttpMethod == "POST")
        {
            var id = operation.Parameters.OfType<OpenApiParameter>().Single(p => p.Name == "id");
            id.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Za-z0-9_-]{1,80}$" };
            StagedImageUploadContract.Describe(operation,
                "Private staged image. Save the POS product to attach it. POS images remain private.");
        }
        return Task.CompletedTask;
    }
}
