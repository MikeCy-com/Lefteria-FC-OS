using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace LefteriaFc.Api.PublicContent;

internal static class StagedImageUploadContract
{
    // The endpoint streams the parts itself. Describe the wire format without enabling form binding.
    internal static void Describe(OpenApiOperation operation, string description)
    {
        var parameters = operation.Parameters ??= [];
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
            Description = description,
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
