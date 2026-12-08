#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Benefits;
using TenderTool.Application.Claims;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Application.Quotes;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Domain.Core;

namespace TenderTool.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddTenderToolApplication(
        this IServiceCollection services)
    {
        services.AddScoped<AppState>();
        services.AddScoped<QuoteService>();
        services.AddScoped(CreateCheckerPackageBuilder);
        services.AddScoped(provider => new ClaimsExperienceReview(
            provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>(),
            provider.GetRequiredService<TenderTool.Domain.Claims.ClaimsRuleSettings>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddScoped(provider => new ClaimsExperienceEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>(),
            provider.GetRequiredService<LocalAutosaveSession>()));
        services.AddScoped<MasterCensusImporter>();
        services.AddScoped<MemberSheetEditor>();
        services.AddScoped(provider => new MemberAgeBenefit(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddScoped<MemberSheetCopy>();
        services.AddScoped<MemberBookCopy>();
        services.AddScoped(provider => new MemberCensusValidation(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Rules.CategoryMasterData>()));
        services.AddScoped(provider => new MemberCleanup(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Rules.CategoryMasterData>(),
            provider.GetRequiredService<MemberSheetEditor>()));
        AddBenefitFieldEditors(services);
        services.AddScoped(provider => new TenderImportWorkflow(
            provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ProgressFileLimits>(),
            provider.GetRequiredService<LocalAutosaveSession>()));
        services.AddScoped(provider => new SchemeEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<ISchemeReferenceData>()));
        services.AddScoped(provider => new ProgressFileService(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<IProgressFileCodec>(),
            provider.GetRequiredService<LocalAutosaveSession>()));

        return services;
    }

    private static CheckerPackageBuilder CreateCheckerPackageBuilder(IServiceProvider provider) =>
        new(provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>(),
            provider.GetRequiredService<TenderTool.Domain.Rules.CategoryMasterData>(),
            provider.GetRequiredService<TenderTool.Domain.Orb.OrbMasterData>());

    private static void AddBenefitFieldEditors(IServiceCollection services)
    {
        AddRichDetailEditors(services);
        services.AddScoped<BenefitCategoryCopyAction>();
        services.AddScoped(provider => new BenefitFieldEditorFactory(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped(provider => new BenefitFieldEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.AccidentalDisabilityEditor>(
            provider => new BenefitFieldEditor.AccidentalDisabilityEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.DismembermentEditor>(
            provider => new BenefitFieldEditor.DismembermentEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.SpouseLsdbEditor>(
            provider => new BenefitFieldEditor.SpouseLsdbEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.TerminalIllnessEditor>(
            provider => new BenefitFieldEditor.TerminalIllnessEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.GlaEditor>(
            provider => new BenefitFieldEditor.GlaEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
        services.AddScoped<BenefitFieldEditor.FamilyCoverEditor>(
            provider => new BenefitFieldEditor.FamilyCoverEditor(
                provider.GetRequiredService<AppState>(),
                provider.GetRequiredService<TenderTool.Domain.Products.ProductRegistry>()));
    }

    private static void AddRichDetailEditors(IServiceCollection services)
    {
        services.AddScoped(provider => new ExtendedFamilyDetailEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Rules.CategoryMasterData>(),
            provider.GetRequiredService<LocalAutosaveSession>()));
        services.AddScoped(provider => new OrbDetailEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Orb.OrbMasterData>(),
            provider.GetRequiredService<LocalAutosaveSession>()));
        services.AddScoped(provider => new GipTipDetailEditor(
            provider.GetRequiredService<AppState>(),
            provider.GetRequiredService<TenderTool.Domain.Rules.CategoryMasterData>(),
            provider.GetRequiredService<LocalAutosaveSession>()));
    }
}
