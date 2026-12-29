using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LefteriaFc.Api.PublicContent;

/// <summary>Admin news never has an implicit/global organization owner.</summary>
public sealed class AdminNewsOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken token)
    {
        var route = context.Description.RelativePath?.Split('?')[0].Trim('/') ?? "";
        var academyGroupPhoto = route is
            "api/admin/football/academy-group-profiles/{groupId}/media" or
            "api/admin/football/academy-group-profiles/{groupId}/photo";
        if (!academyGroupPhoto &&
            route != "api/admin/website/news" &&
            route != "api/admin/website/news/{id}" &&
            route != "api/admin/website/news/{id}/media" &&
            route != "api/admin/website/shop-products" &&
            route != "api/admin/website/shop-products/{id}/image" &&
            route != "api/admin/website/shop-products/{id}/media" ||
            operation.Parameters is null) return Task.CompletedTask;

        foreach (var parameter in operation.Parameters.OfType<OpenApiParameter>()
            .Where(parameter => parameter.Name == "organization_id"))
        {
            parameter.Required = true;
            parameter.Description = academyGroupPhoto
                ? "Exact current Academy group owner; location and city authority are rechecked on every request."
                : "Exact current authorized FC or Academy owner; never a global feed.";
            parameter.Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = academyGroupPhoto
                    ? [JsonValue.Create("lefteria_fc_academy")]
                    : [JsonValue.Create("lefteria_fc"), JsonValue.Create("lefteria_fc_academy")]
            };
        }
        if (academyGroupPhoto)
            AdminAcademyGroupPhotoContract.Describe(operation, context.Description.HttpMethod);
        if (route.StartsWith("api/admin/website/shop-products", StringComparison.Ordinal))
            AdminShopProductImageContract.Describe(operation, route);
        return Task.CompletedTask;
    }
}
