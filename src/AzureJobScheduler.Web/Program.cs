using AzureJobScheduler.Web.Endpoints;
using AzureJobScheduler.Web.Hosting;
using AzureJobScheduler.Web.Observability;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulerOpenTelemetry();
builder.AddSchedulerServices();

var app = builder.Build();
app.UseConfiguredJobScheduler();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();
app.MapJobEndpoints();

await app.MigrateSchedulerDatabaseAsync();

app.Run();
