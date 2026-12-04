using System.Text;
using System.Text.Json.Serialization;
using APIQA.API.Auth;
using APIQA.API.Controllers;
using APIQA.API.Middleware;
using APIQA.Application;
using APIQA.Application.Options;
using APIQA.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;
using APIQA.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration).WriteTo.Console());

    var jwt = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
    if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
        throw new InvalidOperationException("Jwt:Key должен быть не короче 32 символов.");
    builder.Services.AddSingleton(jwt);

    var users = builder.Configuration.GetSection("Users").Get<List<UserEntry>>() ?? new List<UserEntry>();
    builder.Services.AddSingleton<IReadOnlyList<UserEntry>>(users);
    builder.Services.AddSingleton<TokenService>();

    var apiKeys = builder.Configuration.GetSection("Auth").Get<ApiKeyAuthOptions>() ?? new ApiKeyAuthOptions();
    builder.Services.AddSingleton(apiKeys);

    builder.Services.AddAuthentication(o =>
        {
            o.DefaultAuthenticateScheme = "Smart";
            o.DefaultChallengeScheme = "Smart";
        })
        .AddPolicyScheme("Smart", "JWT or API Key", o =>
        {
            o.ForwardDefaultSelector = ctx =>
                ctx.Request.Headers.ContainsKey(ApiKeyAuthenticationHandler.HeaderName)
                    ? ApiKeyAuthenticationHandler.SchemeName
                    : JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(o =>
        {
            o.MapInboundClaims = true;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key))
            };
        })
        .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
            ApiKeyAuthenticationHandler.SchemeName, _ => { });

    builder.Services.AddAuthorization(o =>
    {
        o.AddPolicy("Write", p => p.RequireRole("admin", "ci", "operator"));
        o.AddPolicy("Admin", p => p.RequireRole("admin"));
        o.AddPolicy("Ci", p => p.RequireRole("ci"));
        o.AddPolicy("SecurityWrite", p => p.RequireRole("admin", "ci"));
    });
    var keyDir = Path.Combine(builder.Environment.ContentRootPath, "dpkeys");
    Directory.CreateDirectory(keyDir);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keyDir))
        .SetApplicationName("APIQA");
    builder.Services.AddSingleton(builder.Configuration.GetSection("Assessment").Get<AssessmentOptions>() ?? new AssessmentOptions());

    builder.Services.AddScoped<ScanLockFilter>();
    builder.Services.AddControllers(o => o.Filters.AddService<ScanLockFilter>()).AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo { Title = "APIQA", Version = "v1" });
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
        });
        c.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = "X-Api-Key"
        });
        c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
    });
    builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
        p.WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? new[] { "http://localhost:3000" })
         .AllowAnyHeader().AllowAnyMethod()));

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);

    var zapKey = builder.Configuration["Zap:ApiKey"];
    builder.Services.AddHttpClient("zap", c =>
    {
        c.Timeout = TimeSpan.FromMinutes(20);
        if (!string.IsNullOrWhiteSpace(zapKey))
            c.DefaultRequestHeaders.Add("X-ZAP-API-Key", zapKey);
    });

    var app = builder.Build();

    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<APIQADbContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
            await db.Database.MigrateAsync();
        else
            await db.Database.EnsureCreatedAsync();
        await SchemaPatch.EnsureAsync(db);
        await AssessmentCriterionSeeder.EnsureAsync(db);
        await QualityScoreSeeder.EnsureAsync(db);
        await QualityThresholdSeeder.EnsureAsync(db);
        var named = builder.Configuration.GetSection("Users").Get<List<UserEntry>>() ?? new List<UserEntry>();
        await UserProfileSeeder.EnsureAsync(db, named.Select(u => new UserNameSeed(
            u.Username, u.DisplayName, u.FullNameRu, u.FullNameKz, u.ShortNameRu, u.ShortNameKz)));
    }

    app.UseMiddleware<ExceptionHandlingMiddleware>();
    app.UseMiddleware<RequestLoggingMiddleware>();
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseCors();
    app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    app.MapPrometheusScrapingEndpoint("/metrics");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "API terminated");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
