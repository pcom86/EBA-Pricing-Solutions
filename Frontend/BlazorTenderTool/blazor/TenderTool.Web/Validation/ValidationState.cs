#nullable enable

using TenderTool.Domain.Validation;

namespace TenderTool.Web.Validation;

public sealed class ValidationState
{
    private readonly Dictionary<string, Dictionary<ValidationTarget, IReadOnlyList<ValidationIssue>>> _scopes = [];

    public event Action<string, ValidationTarget>? Changed;

    public IReadOnlyList<ValidationIssue> For(string scope, ValidationTarget target) =>
        _scopes.TryGetValue(scope, out var fields) && fields.TryGetValue(target, out var issues)
            ? issues : [];

    public void Replace(string scope, IEnumerable<ValidationIssue> issues)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentNullException.ThrowIfNull(issues);
        var fields = issues.SelectMany(issue => issue.Targets.Select(target => (target, issue)))
            .GroupBy(item => item.target)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ValidationIssue>)group
                .Select(item => item.issue)
                .DistinctBy(issue => (issue.Message, issue.Severity))
                .ToArray());
        _scopes.TryGetValue(scope, out var previous);
        _scopes[scope] = fields;
        IEnumerable<ValidationTarget> previousTargets = previous is null ? [] : previous.Keys;
        var targets = previousTargets.Concat(fields.Keys).Distinct();
        foreach (var target in targets)
        {
            var before = previous is not null && previous.TryGetValue(target, out var old) ? old : [];
            var after = fields.TryGetValue(target, out var current) ? current : [];
            if (!before.SequenceEqual(after)) Changed?.Invoke(scope, target);
        }
    }

    public void Clear(string scope)
    {
        if (!_scopes.Remove(scope, out var fields)) return;
        foreach (var target in fields.Keys) Changed?.Invoke(scope, target);
    }
}
