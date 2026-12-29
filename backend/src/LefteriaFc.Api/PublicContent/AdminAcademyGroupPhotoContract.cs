using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using static LefteriaFc.Api.PublicContent.StagedImageUploadContract;

namespace LefteriaFc.Api.PublicContent;

// The handlers validate streamed multipart content and raw JSON without model binding.
internal static class AdminAcademyGroupPhotoContract
{
    internal static void Describe(OpenApiOperation operation, string? method)
    {
        var parameters = operation.Parameters!;
        parameters.OfType<OpenApiParameter>().Single(p => p.Name == "groupId").Schema = GroupId();
        if (method == "POST")
        {
            StagedImageUploadContract.Describe(operation, "Private staged image for this Academy group only.");
            return;
        }

        if (method == "PUT")
        {
            parameters.Add(new OpenApiParameter
            {
                Name = "X-Lefteria-Admin", In = ParameterLocation.Header, Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("1")] }
            });
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Description = "Select an exact staged variant or clear the private photo with two nulls.",
                Content = Json(WithImage(("expected_revision", Revision("9007199254740990"))))
            };
        }
        operation.Responses!["200"] = new OpenApiResponse
        {
            Description = "Current private group photo selection, including its revision after removal.",
            Content = Json(WithImage(
                ("organization_id", new() { Type = JsonSchemaType.String, Enum = [JsonValue.Create("lefteria_fc_academy")] }),
                ("group_id", GroupId()), ("revision", Revision("9007199254740991"))))
        };
    }

    private static OpenApiSchema GroupId() => new()
    {
        Type = JsonSchemaType.String, MinLength = 1, MaxLength = 128, Pattern = "^[A-Za-z0-9_-]{1,128}$"
    };

    private static OpenApiSchema Revision(string maximum) => new()
        { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0", Maximum = maximum };

    private static OpenApiSchema WithImage(params (string Name, OpenApiSchema Schema)[] fields)
    {
        var schema = ObjectSchema([.. fields,
            ("asset_id", new() { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "uuid",
                Pattern = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$" }),
            ("variant", new() { Type = JsonSchemaType.String | JsonSchemaType.Null, Pattern = "^(original|large|medium|small)$" })]);
        // Both keys are required. Reject exactly one null without losing nullable client types.
        schema.Not = new OpenApiSchema { OneOf = [IsNull("asset_id"), IsNull("variant")] };
        return schema;
    }

    private static OpenApiSchema IsNull(string field) => new()
    {
        Type = JsonSchemaType.Object,
        Properties = new Dictionary<string, IOpenApiSchema> { [field] = new OpenApiSchema { Type = JsonSchemaType.Null } }
    };

    private static Dictionary<string, OpenApiMediaType> Json(OpenApiSchema schema) =>
        new() { ["application/json"] = new() { Schema = schema } };
}
