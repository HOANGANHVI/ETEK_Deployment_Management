using ETEK.DeploymentManagement.Api;
using ETEK.DeploymentManagement.Infrastructure;
using ETEK.DeploymentManagement.Infrastructure.Configuration;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// Local, git-ignored .env (SYS credentials etc.). Real environment variables always win; ignored in Testing.
var dotEnv = DotEnv.ForConfiguration(builder.Environment.EnvironmentName, builder.Environment.ContentRootPath);
if (dotEnv.Values.Count > 0) builder.Configuration.AddInMemoryCollection(dotEnv.Values);
Host_Guard(builder);   // after .env, so the file cannot switch on anonymous read in Production

builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks();

// Authentication (D-014): OIDC/JWT is wired only when an authority is configured. No provider exists yet, so this is
// UNVERIFIED against a real IdP (BLOCKED); without it every caller is anonymous and data endpoints answer 401.
// There is deliberately no local username/password system.
var authority = builder.Configuration["Auth:Authority"];
if (!string.IsNullOrWhiteSpace(authority))
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
    {
        o.Authority = authority;
        o.Audience = builder.Configuration["Auth:Audience"];
        o.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    });
else
    builder.Services.AddAuthentication();

var app = builder.Build();

// Opt-in only: applying migrations is an operational decision, never implicit in Production.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseAuthentication();
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Ok(new
{
    name = "ETEK Deployment Management API",
    sysIntegrationEnabled = app.Configuration.GetValue<bool>("SysIntegration:Enabled")
}));
app.MapSysEndpoints();

app.Run();

// D-015: anonymous read must never be on in Production. Fail fast instead of silently exposing data.
static WebApplicationBuilder Host_Guard(WebApplicationBuilder b)
{
    if (b.Environment.IsProduction() && b.Configuration.GetValue<bool>("Access:AllowAnonymousRead"))
        throw new InvalidOperationException("Access:AllowAnonymousRead must not be enabled in Production (D-015).");
    return b;
}

public partial class Program;
