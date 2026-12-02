using APIQA.FileService.Services;
using Minio;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((ctx, lc) => lc.WriteTo.Console());

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<IMinioClient>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>().GetSection("MinIO");
    return new MinioClient()
        .WithEndpoint(cfg["Endpoint"] ?? "localhost:9000")
        .WithCredentials(cfg["AccessKey"] ?? "minioadmin", cfg["SecretKey"] ?? "minioadmin")
        .WithSSL(bool.Parse(cfg["UseSSL"] ?? "false"))
        .Build();
});
builder.Services.AddScoped<IMinioStorageService, MinioStorageService>();

var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var store = scope.ServiceProvider.GetRequiredService<IMinioStorageService>();
    try { await store.EnsureBucketsAsync(); }
    catch (Exception ex) { app.Logger.LogWarning(ex, "MinIO buckets not ready yet"); }
}

app.Run();
