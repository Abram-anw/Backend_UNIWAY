using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace UniWay.WebApi.Swagger;

/// <summary>
/// Adds summaries and concrete request/response examples to the four auth operations.
/// Microsoft.OpenApi v2 uses JSON nodes for examples, so no extra example package is needed.
/// </summary>
public sealed class AuthExamplesOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var route = context.ApiDescription.RelativePath ?? string.Empty;
        var method = context.ApiDescription.HttpMethod?.ToUpperInvariant() ?? "GET";

        switch ($"{method} {route}")
        {
            case "POST api/auth/login":
                operation.Summary = "Authenticate a user";
                operation.Description = "Returns a 15-minute access token and a 30-day refresh token. The role is read from the database, never from the request.";
                operation.Security = new List<OpenApiSecurityRequirement>();
                SetRequestBody(operation, """
                    {"loginIdentifier": "student01", "password": "<development password>"}
                    """);
                SetResponseExample(operation, TokenExample());
                break;

            case "POST api/auth/refresh":
                operation.Summary = "Refresh an access token";
                operation.Description = "Rotates the refresh token: the old token is revoked and cannot be reused. Reuse revokes all active sessions for that user.";
                operation.Security = new List<OpenApiSecurityRequirement>();
                SetRequestBody(operation, """{"refreshToken": "<refresh token from login>"}""");
                SetResponseExample(operation, TokenExample());
                break;

            case "POST api/auth/logout":
                operation.Summary = "Log out";
                operation.Description = "Revokes the supplied refresh token. Safe to call with an expired access token.";
                operation.Security = new List<OpenApiSecurityRequirement>();
                SetRequestBody(operation, """{"refreshToken": "<refresh token to revoke>"}""");
                SetResponseExample(operation, """{"message": "Logged out successfully."}""");
                break;

            case "GET api/auth/me":
                operation.Summary = "Get current user";
                operation.Description = "Requires `Authorization: Bearer <access token>`. The user is re-read from the database.";
                SetResponseExample(operation, """
                    {"userId":"3f2b1c9e-...","username":"student1","fullName":"UNIWAY Test Student","email":"student1@uniway.test","role":"student","isActive":true}
                    """);
                break;
        }
    }

    private static string TokenExample() => """
        {
          "accessToken": "<jwt access token>",
          "tokenType": "Bearer",
          "expiresIn": 900,
          "refreshToken": "<opaque refresh token>",
          "user": {
            "userId": "3f2b1c9e-...",
            "username": "student1",
            "fullName": "UNIWAY Test Student",
            "email": "student1@uniway.test",
            "role": "student",
            "isActive": true
          }
        }
        """;

    private static void SetRequestBody(OpenApiOperation operation, string jsonExample)
    {
        var content = operation.RequestBody?.Content;
        if (content is null || !content.TryGetValue("application/json", out var mediaType))
        {
            return;
        }

        mediaType.Example = JsonNode.Parse(jsonExample);
    }

    private static void SetResponseExample(OpenApiOperation operation, string jsonExample)
    {
        var responses = operation.Responses;
        if (responses is null || !responses.TryGetValue("200", out var response))
        {
            return;
        }

        var content = response?.Content;
        if (content is null || !content.TryGetValue("application/json", out var mediaType))
        {
            return;
        }

        mediaType.Example = JsonNode.Parse(jsonExample);
    }
}
