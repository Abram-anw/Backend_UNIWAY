using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure;
using UniWay.Infrastructure.Identity;
using UniWay.WebApi.Extensions;
using UniWay.WebApi.Middleware;
using UniWay.WebApi.Swagger;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// --- CORS for Web Dashboard integration -------------------------------------
const string webDashboardCorsPolicy = "UniWayWebCors";
var configuredCorsOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy(webDashboardCorsPolicy, policy =>
    {
        if (configuredCorsOrigins.Length > 0)
        {
            policy.WithOrigins(configuredCorsOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.SetIsOriginAllowed(origin =>
                Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)));
        }

        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("X-Document-Version", "ETag", "Content-Disposition");
    });
});

// Existing Infrastructure DI extension: DbContext, options and all auth services.
// There is no second AddDbContext registration anywhere.
builder.Services.AddInfrastructure(builder.Configuration);

// --- JWT authentication -----------------------------------------------------
// The secret is never in appsettings.json: it comes from User Secrets locally or
// from the JWT__Secret environment variable in deployed environments.
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var signingSecret = jwtSection["Secret"];
if (string.IsNullOrWhiteSpace(signingSecret) || signingSecret.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Secret is missing or too short. Set it with 'dotnet user-secrets set \"Jwt:Secret\" <value>' or the JWT__Secret environment variable.");
}

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingSecret));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"] ?? "UniWay",
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"] ?? "UniWayClients",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = ClaimTypes.Role
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.StaffProfileAccess, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(
                  UserRoles.Doctor,
                  UserRoles.DoctorAdmin,
                  UserRoles.Affairs,
                  UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.DoctorAdminOnly, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(UserRoles.DoctorAdmin));

    options.AddPolicy(AuthorizationPolicies.StudentOnly, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.AffairsOnly, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(UserRoles.Affairs));

    options.AddPolicy(AuthorizationPolicies.AcademicRecordStaffDownload, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(
                  UserRoles.DoctorAdmin,
                  UserRoles.Affairs,
                  UserRoles.Admin));
});

// --- Swagger with Bearer support -------------------------------------------
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "UNIWAY API",
        Version = "v1",
        Description = "Backend authentication and session management. Obtain a token from POST /api/auth/login, then click Authorize."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter the JWT access token (without the 'Bearer ' prefix)."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string> { "access" }
    });

    // Clears security from the anonymous auth endpoints and documents /api/auth/me.
    options.OperationFilter<AuthExamplesOperationFilter>();
});

builder.Services.AddTransient<GlobalExceptionMiddleware>();

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "UNIWAY API v1");
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors(webDashboardCorsPolicy);

// Authentication must run before authorization.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).AllowAnonymous();

// Development-only seeding. Requires BOTH conditions; the seeder re-checks them itself.
// It is intentionally NOT executed during Phase E because the migration is still pending.
if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("SeedDevAccounts"))
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<IDevAccountSeeder>();
    var summary = await seeder.SeedAsync();
    app.Logger.LogInformation(
        "Dev seed summary: created [{Created}], skipped [{Skipped}].",
        string.Join(", ", summary.CreatedUsernames),
        string.Join(", ", summary.SkippedUsernames));
}

app.Run();

public partial class Program;
