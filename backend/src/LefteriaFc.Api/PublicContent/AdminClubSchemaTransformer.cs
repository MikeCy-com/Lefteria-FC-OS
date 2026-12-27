using LefteriaFc.Application.PublicContent;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Text.Json.Nodes;

namespace LefteriaFc.Api.PublicContent;

public sealed class AdminClubSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken token)
    {
        if (context.JsonTypeInfo.Type == typeof(AdminClubEditable) && schema.Properties is not null)
        {
            schema.Description = "Complete safe public club fields only. Null clears optional fields. Unknown keys and duplicate JSON keys are rejected.";
            schema.AdditionalPropertiesAllowed = false;
            foreach (var (field, maximum) in new[] { ("name", 200), ("greek_name", 200), ("description", 20000), ("motto", 1000),
                ("history", 100000), ("logo_url", 2048), ("stadium_image_url", 2048), ("city", 200), ("country", 100),
                ("address", 1000), ("email", 254), ("phone", 40), ("website", 2048) })
                schema.Properties[field] = new OpenApiSchema
                { Type = field == "name" ? JsonSchemaType.String : JsonSchemaType.String | JsonSchemaType.Null, MaxLength = maximum, MinLength = field == "name" ? 1 : 0 };
            // Nullable numeric JSON metadata otherwise inherits the web JSON
            // string-number convention, unlike our strict command parser.
            schema.Properties["founded"] = new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null, Format = "int32" };
            schema.Properties["social_links"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object, MaxProperties = 5,
                Description = "Only facebook, instagram, twitter, youtube and tiktok; values are nonempty safe HTTPS URLs.",
                AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 2048 }
            };
        }
        return Task.CompletedTask;
    }
}

public sealed class AdminClubOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken token)
    {
        // Minimal API descriptions can retain the route group's leading slash.
        // Match the exact normalized route rather than missing the required scope
        // contract when the description is "/api/admin/club".
        var route = context.Description.RelativePath?.Split('?')[0].Trim('/');
        if (route is ("api/admin/club" or "api/admin/club/media/{slot}") && operation.Parameters is not null)
            foreach (var parameter in operation.Parameters.OfType<OpenApiParameter>().Where(value => value.Name == "organization_id"))
            {
                parameter.Required = true;
                parameter.Description = "One current authorized owner; no implicit or global organization.";
                parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                    Enum = [JsonValue.Create("lefteria_fc"), JsonValue.Create("lefteria_fc_academy")] };
            }
        if (route == "api/admin/club/media/{slot}" && context.Description.HttpMethod == "POST")
            DescribeImageUpload(operation);
        return Task.CompletedTask;
    }

    // The endpoint streams the parts itself. Describe the wire format without enabling form binding.
    private static void DescribeImageUpload(OpenApiOperation operation)
    {
        var parameters = operation.Parameters ??= [];
        var slot = parameters.OfType<OpenApiParameter>().Single(p => p.Name == "slot");
        slot.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
            Enum = [JsonValue.Create("logo"), JsonValue.Create("stadium")] };
        parameters.Add(new OpenApiParameter
        {
            Name = "X-Lefteria-Admin", In = ParameterLocation.Header, Required = true,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("1")] }
        });
        parameters.Add(new OpenApiParameter
        {
            Name = "Idempotency-Key", In = ParameterLocation.Header, Required = true,
            Description = "Reuse the same UUID only when retrying the same upload.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" }
        });
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Description = "Send UTF-8 alt text first, followed by one JPEG, PNG or WebP file up to 10 MiB.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new() { Schema = ObjectSchema(
                    ("alt", new() { Type = JsonSchemaType.String, MinLength = 1, MaxLength = 500 }),
                    ("file", new() { Type = JsonSchemaType.String, Format = "binary" })) }
            }
        };
        var variant = ObjectSchema(("name", Text()), ("content_type", Text()),
            ("width", Number()), ("height", Number()), ("bytes", Number()));
        operation.Responses!["200"] = new OpenApiResponse
        {
            Description = "Private staged image. Save the club profile to publish this slot.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new() { Schema = ObjectSchema(
                    ("asset_id", new() { Type = JsonSchemaType.String, Format = "uuid" }),
                    ("url", Text()), ("variant", Text()), ("content_type", Text()),
                    ("width", Number()), ("height", Number()),
                    ("variants", new() { Type = JsonSchemaType.Array, Items = variant })) }
            }
        };

        static OpenApiSchema Text() => new() { Type = JsonSchemaType.String };
        static OpenApiSchema Number() => new() { Type = JsonSchemaType.Integer, Format = "int32" };
        static OpenApiSchema ObjectSchema(params (string Name, OpenApiSchema Schema)[] fields) => new()
        {
            Type = JsonSchemaType.Object, AdditionalPropertiesAllowed = false,
            Properties = fields.ToDictionary(field => field.Name, field => (IOpenApiSchema)field.Schema),
            Required = fields.Select(field => field.Name).ToHashSet()
        };
    }
}
