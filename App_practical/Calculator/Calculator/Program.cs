using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);
var metricsPath = builder.Configuration["Monitoring:MetricsPath"] ?? "/metrics";

builder.Services.AddControllersWithViews();
builder.Services.AddOpenTelemetry().WithMetrics(metrics =>
{
    metrics.AddMeter("Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.Http.Connections");
    metrics.AddPrometheusExporter();
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapPrometheusScrapingEndpoint(metricsPath);

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Calculator}/{action=Index}/{id?}");

app.Run();
