using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using static LefteriaFc.Api.PublicContent.StagedImageUploadContract;

namespace LefteriaFc.Api.PublicContent;

// These endpoints validate raw JSON and multipart requests before selecting an image.
internal static class AdminShopProductImageContract
{
    internal static void Describe(OpenApiOperation operation, string route)
    {
        if (route == "api/admin/website/shop-products")
        {
            var item = ObjectSchema(("id", ImportedProductId()), ("name", Text()),
                ("imported_image_url", ImageUrl()), ("image_url", ImageUrl()),
                ("has_override", Flag()), ("version", Version()));
            operation.Responses!["200"] = Response("Existing merchandise and its current image revision.",
                ObjectSchema(("organization_id", Owner()), ("products", new() { Type = JsonSchemaType.Array, MaxItems = 500, Items = item })));
            return;
        }

        var id = operation.Parameters!.OfType<OpenApiParameter>().Single(p => p.Name == "id");
        id.Schema = ProductId();
        if (route == "api/admin/website/shop-products/{id}/media")
        {
            StagedImageUploadContract.Describe(operation,
                "Private staged image. Save the merchandise image to publish this variant.");
            return;
        }

        operation.Parameters!.Add(new OpenApiParameter
        {
            Name = "X-Lefteria-Admin", In = ParameterLocation.Header, Required = true,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("1")] }
        });
        // The client omits null-only properties from writable types. Keep both keys
        // required and nullable, then reject exactly one null at the object level.
        var image = ObjectSchema(("expected_version", ExpectedVersion()),
            ("asset_id", new() { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "uuid", Pattern = "^[a-f0-9-]+$" }),
            ("variant", new() { Type = JsonSchemaType.String | JsonSchemaType.Null, Pattern = "^(original|large|medium|small)$" }));
        image.Not = new OpenApiSchema { OneOf = [IsNull("asset_id"), IsNull("variant")] };
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Description = "Publish an exact staged variant or restore the original by sending both image fields as null.",
            Content = Json(image)
        };
        operation.Responses!["200"] = Response("Saved image revision. The override URL is null after restoration.",
            ObjectSchema(("organization_id", Owner()), ("product_id", ProductId()), ("version", Version()),
                ("image_url", ImageUrl()), ("has_override", Flag())));
    }

    private static OpenApiSchema IsNull(string field) => new()
    {
        Type = JsonSchemaType.Object,
        Properties = new Dictionary<string, IOpenApiSchema> { [field] = new OpenApiSchema { Type = JsonSchemaType.Null } }
    };
    private static OpenApiSchema ImportedProductId() => new()
    {
        Type = JsonSchemaType.String, MinLength = 1, MaxLength = 128,
        Pattern = @"^(?!\s)(?![\s\S]*\s$)[^\x00-\x1f\x7f-\x9f]+$"
    };
    private static OpenApiSchema ProductId() => new()
    {
        Type = JsonSchemaType.String, MinLength = 1, MaxLength = 128,
        Pattern = @"^(?!\.{1,2}$)(?!\s)(?![\s\S]*\s$)[^/\\\x00-\x1f\x7f-\x9f]+$"
    };
    private static OpenApiSchema Owner() => new() { Type = JsonSchemaType.String,
        Enum = [JsonValue.Create("lefteria_fc"), JsonValue.Create("lefteria_fc_academy")] };
    private static OpenApiSchema Text() => new() { Type = JsonSchemaType.String };
    private static OpenApiSchema Flag() => new() { Type = JsonSchemaType.Boolean };
    private static OpenApiSchema ImageUrl() => new() { Type = JsonSchemaType.String | JsonSchemaType.Null };
    private static OpenApiSchema Version() => new() { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0" };
    private static OpenApiSchema ExpectedVersion() => new()
        { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0", Maximum = "9007199254740990" };
    private static Dictionary<string, OpenApiMediaType> Json(OpenApiSchema schema) =>
        new() { ["application/json"] = new() { Schema = schema } };
    private static OpenApiResponse Response(string description, OpenApiSchema schema) =>
        new() { Description = description, Content = Json(schema) };
}
