#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Quotes;
using TenderTool.Application.Progress;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Application.Schemes.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure;
using TenderTool.Infrastructure.Schemes;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Tests.Schemes;
using TenderTool.Infrastructure.Progress;
using TenderTool.Infrastructure.Products;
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
    public void InfrastructureRegistersReferenceDataServicesAsScoped()
    {
        var services = new ServiceCollection()
            .AddTenderToolInfrastructure();

        AssertRegisteredScoped<ReferenceDataDbContext>(services);
        AssertRegisteredScoped<
            ISchemeReferenceData,
            EfSchemeReferenceData>(services);
        AssertRegisteredScoped<
            ISchemeReferenceImporter,
            EfSchemeReferenceImporter>(services);
        AssertRegisteredScoped<IProgressFileCodec, ProgressFileCodec>(services);
        Assert.Contains(
            services,
            descriptor =>
                descriptor.ServiceType == typeof(TimeProvider)
                && descriptor.Lifetime == ServiceLifetime.Singleton);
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
