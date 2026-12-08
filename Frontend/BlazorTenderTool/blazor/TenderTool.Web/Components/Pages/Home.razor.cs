#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Dashboard;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;
using TenderTool.Web.Navigation;
using TenderTool.Web.Validation;
using DomainValidation = TenderTool.Domain.Rules.Validation;

namespace TenderTool.Web.Components.Pages;

public partial class Home
{
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ProductRegistry Products { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;

    private TenderDashboardSummary Summary { get; set; } = default!;
    private IReadOnlyList<ValidationIssue> ValidationIssues =>
        SchemeValidator.Validate(State.ActiveQuote.Scheme).Select(SchemeValidationPresentation.Present)
            .Concat(DomainValidation.ValidateCategories(State.Categories).Select(issue =>
                issue.Field == "name"
                    ? LegacyValidationAdapter.Field(issue, new ValidationTarget("categories", "name",
                        issue.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    : issue))
            .ToArray();
    private TenderImportResult? _pendingImport;
    private string? _assignmentStatus;
    private bool _showAssignment;
    private int _assignmentVersion;

    protected override void OnInitialized() => RefreshSummary();

    private void HandleImported(TenderImportResult import)
    {
        _pendingImport = import;
        _assignmentStatus = null;
        _showAssignment = true;
        _assignmentVersion++;
        RefreshSummary();
        ShellState.NotifyChanged();
    }

    private void HandleAssignmentApplied()
    {
        RefreshSummary();
        _pendingImport = null;
        _showAssignment = false;
        _assignmentStatus = "Assignment applied and saved locally.";
        ShellState.NotifyChanged();
    }

    private void HandleAssignmentCancelled() => _showAssignment = false;

    private void ReopenAssignment()
    {
        _assignmentStatus = null;
        _showAssignment = true;
    }

    private void RefreshSummary() =>
        Summary = new TenderDashboardProjector(Products).Project(State);
}
