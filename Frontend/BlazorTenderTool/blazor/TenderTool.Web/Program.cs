using Microsoft.AspNetCore.Components.Server.Circuits;
using TenderTool.Application;
using TenderTool.Application.Progress;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.PricingApi;
using TenderTool.Infrastructure.Products;
using TenderTool.Web;
using TenderTool.Web.Components;
using TenderTool.Web.Navigation;
using TenderTool.Web.Validation;

var builder = WebApplication.CreateBuilder(args);

var legacyAutosavePath = ConfigureAutosave(builder);
ConfigureApplicationServices(builder);
await ConfigurePricingApiAsync(builder, legacyAutosavePath);
ConfigureWebServices(builder);

var app = builder.Build();
_ = app.Services.GetRequiredService<ProductRegistry>();

ConfigureRequestPipeline(app);
app.Run();

static string ConfigureAutosave(WebApplicationBuilder builder)
{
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
    builder.Services.AddFastApiAutosave(new AutosaveClientOptions
    {
        SaveInterval = localSettings.GetValue<TimeSpan>("SaveInterval"),
        MaximumSnapshotBytes = 64 * 1024 * 1024
    });
    return Path.GetFullPath(databasePath);
}

static void ConfigureApplicationServices(WebApplicationBuilder builder)
{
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
}

static async Task ConfigurePricingApiAsync(
    WebApplicationBuilder builder,
    string legacyAutosavePath)
{
    builder.Services.AddPricingApiClient(builder.Configuration);

    var bootstrapOptions = builder.Configuration
        .GetRequiredSection(PricingApiOptions.SectionName).Get<PricingApiOptions>()
        ?? throw new InvalidOperationException("PricingApi configuration is required.");
    var apiAddress = new Uri(bootstrapOptions.BaseUrl, UriKind.Absolute);
    if (!LocalRequestPolicy.IsLocalHost(apiAddress.Host))
    {
        throw new InvalidOperationException(
            "FastAPI is restricted to local clients; PricingApi:BaseUrl must use a loopback host.");
    }

    using var bootstrapHttp = PricingApiHttpClient.Create(bootstrapOptions);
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

    var migration = await new LegacyAutosaveMigrator(
        bootstrapApi,
        maximumSnapshotBytes: 64 * 1024 * 1024)
        .MigrateAsync(legacyAutosavePath);
    if (migration.ImportedCount > 0)
    {
        Console.WriteLine(
            $"Migrated {migration.ImportedCount:N0} existing autosave(s) to FastAPI. "
            + "The original SQLite database was preserved.");
    }
}

static void ConfigureWebServices(WebApplicationBuilder builder)
{
    builder.Services.AddScoped<CircuitHandler, LocalAutosaveCircuitHandler>();
    builder.Services.AddScoped<EditorNavigationGuard>();
    builder.Services.AddScoped<EditorInputCommitter>();
    builder.Services.AddScoped<ShellStateNotifier>();
    builder.Services.AddScoped<ValidationState>();
    // Provides content-versioned stylesheet URLs without mapping MVC endpoints.
    builder.Services.AddMvcCore().AddRazorViewEngine();

    builder.Services.AddRazorComponents()
        .AddInteractiveServerComponents();
}

static void ConfigureRequestPipeline(WebApplication app)
{
    app.Use(async (context, next) =>
    {
        if (!Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}", UriKind.Absolute, out var request)
            || !LocalRequestPolicy.IsAllowed(
                context.Connection.RemoteIpAddress,
                request,
                context.Request.Headers.Origin.ToString(),
                context.Request.Headers["Sec-Fetch-Site"].ToString()))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(context);
    });

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error", createScopeForErrors: true);
    }

    app.UseStaticFiles();
    app.UseAntiforgery();

    app.MapRazorComponents<App>()
        .AddInteractiveServerRenderMode();
}
