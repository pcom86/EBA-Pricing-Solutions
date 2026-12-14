#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Application.Progress;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Application.Schemes.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Schemes;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Tests.Schemes;
using TenderTool.Infrastructure.Progress;
using TenderTool.Infrastructure.Products;
using TenderTool.Infrastructure.PricingApi;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public async Task ApplicationServicesAreScopedAndTenderStateIsIsolated()
    {
        var services = new ServiceCollection()
            .AddTenderToolApplication();
        services.AddScoped<ISchemeReferenceData, SchemeEditorReferenceData>();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();

        var firstService = firstScope.ServiceProvider
            .GetRequiredService<QuoteService>();
        var secondService = secondScope.ServiceProvider
            .GetRequiredService<QuoteService>();

        firstService.TryAddQuote();

        Assert.Equal(2, firstService.Quotes.Count);
        Assert.Single(secondService.Quotes);
        var firstState = firstScope.ServiceProvider.GetRequiredService<AppState>();
        var secondState = secondScope.ServiceProvider.GetRequiredService<AppState>();
        Assert.Same(firstState.ActiveQuote, firstService.ActiveQuote);
        Assert.Same(firstState, firstScope.ServiceProvider.GetRequiredService<AppState>());
        Assert.NotSame(firstState, secondState);
        AssertRegisteredScoped<AppState>(services);
        AssertRegisteredScoped<QuoteService>(services);
        AssertRegisteredScoped<BenefitFieldEditor>(services);
        AssertRegisteredScoped<SchemeEditor>(services);
        AssertRegisteredScoped<ProgressFileService>(services);
        var firstEditor = firstScope.ServiceProvider.GetRequiredService<SchemeEditor>();
        Assert.Same(firstEditor, firstScope.ServiceProvider.GetRequiredService<SchemeEditor>());
        Assert.NotSame(firstEditor, secondScope.ServiceProvider.GetRequiredService<SchemeEditor>());
        var firstBenefitEditor = firstScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor>();
        Assert.Same(
            firstBenefitEditor,
            firstScope.ServiceProvider.GetRequiredService<BenefitFieldEditor>());
        Assert.NotSame(
            firstBenefitEditor,
            secondScope.ServiceProvider.GetRequiredService<BenefitFieldEditor>());
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(TenderState));
    }

    [Fact]
    public void InfrastructureRegistersProgressServicesWithoutLocalReferenceDatabase()
    {
        var services = new ServiceCollection()
            .AddTenderToolInfrastructure();

        AssertRegisteredScoped<IProgressFileCodec, ProgressFileCodec>(services);
        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(ReferenceDataDbContext));
        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(ISchemeReferenceData));
        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(ISchemeReferenceImporter));
        Assert.Contains(
            services,
            descriptor =>
                descriptor.ServiceType == typeof(TimeProvider)
                && descriptor.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void PricingApiRegistersSchemeReferenceServicesThroughApiClient()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PricingApi:BaseUrl"] = "http://localhost:8000",
            })
            .Build();
        var services = new ServiceCollection()
            .AddPricingApiClient(configuration);

        AssertRegisteredScoped<ISchemeReferenceData, ApiSchemeReferenceData>(services);
        AssertRegisteredScoped<ISchemeReferenceImporter, ApiSchemeReferenceImporter>(services);
    }

    [Fact]
    public void AutosaveIsRegisteredThroughFastApi()
    {
        var services = new ServiceCollection()
            .AddFastApiAutosave(new AutosaveClientOptions());

        AssertRegisteredScoped<IAutosaveRepository, ApiAutosaveRepository>(services);
    }

    private static void AssertRegisteredScoped<TService>(
        IServiceCollection services)
    {
        Assert.Equal(
            ServiceLifetime.Scoped,
            services.Single(
                descriptor =>
                    descriptor.ServiceType == typeof(TService))
                .Lifetime);
    }

    private static void AssertRegisteredScoped<TService, TImplementation>(
        IServiceCollection services)
        where TImplementation : TService
    {
        var descriptor = Assert.Single(
            services,
            registration =>
                registration.ServiceType == typeof(TService));

        Assert.Equal(typeof(TImplementation), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }
}
