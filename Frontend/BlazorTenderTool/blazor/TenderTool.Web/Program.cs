using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application;
using TenderTool.Application.Progress;
using TenderTool.Infrastructure;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.PricingApi;
using TenderTool.Infrastructure.Products;
using TenderTool.Domain.Products;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Claims;
using TenderTool.Web;
using TenderTool.Web.Components;
using TenderTool.Web.Navigation;
using TenderTool.Web.Validation;

var builder = WebApplication.CreateBuilder(args);

var localSettings = builder.Configuration.GetRequiredSection("LocalAutosave");
var listenUrl = localSettings["ListenUrl"]
    ?? throw new InvalidOperationException("LocalAutosave:ListenUrl is required.");
if (!Uri.TryCreate(listenUrl, UriKind.Absolute, out var listener)
    || !LocalRequestPolicy.IsLocalHost(listener.Host)
    || listener.Scheme is not ("http" or "https"))
{
    throw new InvalidOperationException("Local autosave requires a loopback HTTP(S) listener.");
}

builder.WebHost.UseUrls(listenUrl);
var databasePath = localSettings["DatabasePath"] ?? Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    localSettings["DirectoryName"] ?? throw new InvalidOperationException("LocalAutosave:DirectoryName is required."),
    localSettings["DatabaseFileName"] ?? throw new InvalidOperationException("LocalAutosave:DatabaseFileName is required."));
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
builder.Services.AddLocalAutosave(new AutosaveDatabaseOptions
{
    DatabasePath = databasePath,
    Retention = localSettings.GetValue<TimeSpan>("Retention"),
    LeaseDuration = localSettings.GetValue<TimeSpan>("LeaseDuration"),
    SaveInterval = localSettings.GetValue<TimeSpan>("SaveInterval")
});

builder.Services.AddTenderToolApplication();
var claimsRules = builder.Configuration.GetSection("ClaimsExperience").Get<ClaimsRuleSettings>()
    ?? new ClaimsRuleSettings();
claimsRules.Validate();
builder.Services.AddSingleton(claimsRules);
var progressLimits = builder.Configuration.GetRequiredSection("ProgressFiles").Get<ProgressFileLimits>()
    ?? throw new InvalidOperationException("ProgressFiles configuration is required.");
progressLimits.Validate();
builder.Services.AddSingleton(progressLimits);
builder.Services.AddTenderToolInfrastructure();
builder.Services.AddPricingApiClient(builder.Configuration);

// All pricing-engine traffic goes through the pricing API, including the
// reference datasets the editors need at startup.
var bootstrapOptions = builder.Configuration
    .GetRequiredSection(PricingApiOptions.SectionName).Get<PricingApiOptions>()
    ?? throw new InvalidOperationException("PricingApi configuration is required.");
using var bootstrapHttp = new HttpClient
{
    BaseAddress = new Uri(bootstrapOptions.BaseUrl, UriKind.Absolute),
    Timeout = TimeSpan.FromSeconds(bootstrapOptions.TimeoutSeconds),
};
var bootstrapApi = new PricingApiClient(bootstrapHttp, bootstrapOptions);
try
{
    builder.Services.AddLocalProducts(await ApiReferenceData.LoadProductsAsync(bootstrapApi));
}
catch (HttpRequestException exception)
{
    throw new InvalidOperationException(
        $"Pricing API is unreachable at {bootstrapOptions.BaseUrl}; start it before the web app.",
        exception);
}
var orbReferences = await ApiReferenceData.LoadOrbAsync(bootstrapApi);
builder.Services.AddSingleton<IOrbMasterReferenceData>(orbReferences);
builder.Services.AddSingleton<OrbMasterData>();
builder.Services.AddScoped<CircuitHandler, LocalAutosaveCircuitHandler>();
builder.Services.AddScoped<EditorNavigationGuard>();
builder.Services.AddScoped<EditorInputCommitter>();
builder.Services.AddScoped<ShellStateNotifier>();
builder.Services.AddScoped<ValidationState>();
// Provides content-versioned stylesheet URLs without mapping MVC endpoints.
builder.Services.AddMvcCore().AddRazorViewEngine();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();
_ = app.Services.GetRequiredService<ProductRegistry>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AutosaveDbContext>>();
    await using var database = await factory.CreateDbContextAsync();
    await database.Database.EnsureCreatedAsync();
}

app.Use(async (context, next) =>
{
    if (!Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}", UriKind.Absolute, out var request)
        || !LocalRequestPolicy.IsAllowed(
        context.Connection.RemoteIpAddress, request, context.Request.Headers.Origin.ToString(),
        context.Request.Headers["Sec-Fetch-Site"].ToString()))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next(context);
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
