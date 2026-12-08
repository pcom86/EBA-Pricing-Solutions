#nullable enable

using System.Text.RegularExpressions;

namespace TenderTool.Tests.Presentation;

public sealed class ValidationControlGuardTests
{
    private static readonly Regex EditableStarts = new(
        @"<(input|select|textarea)\b", RegexOptions.IgnoreCase);
    private static readonly Regex EditableElements = new(
        """<(input|select|textarea)\b(?:"[^"]*"|'[^']*'|[^'"<>])*>""",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex ValidationAttributes = new(
        """@attributes\s*=\s*['"]validation\.Attributes\s*\(""",
        RegexOptions.IgnoreCase);

    [Theory]
    [InlineData("Benefits", "BenefitField.razor")]
    [InlineData("Benefits", "GipTipDetailEditor.razor")]
    [InlineData("Benefits", "OrbDetailEditor.razor")]
    [InlineData("Schemes", "SchemeChoice.razor")]
    [InlineData("Members", "MemberSheetGrid.razor")]
    [InlineData("Pages", "PremiumRefundEditor.razor")]
    public void MigratedControlsUseSharedValidationAttributes(string folder, string file)
    {
        var path = Path.Combine(TestRepositoryRoot.FindSolutionRoot(), "TenderTool.Web", "Components", folder, file);
        var markup = File.ReadAllText(path);
        var elements = EditableElements.Matches(markup);
        Assert.NotEmpty(elements);
        Assert.Equal(EditableStarts.Matches(markup).Count, elements.Count);
        Assert.All(elements.Cast<Match>(), element =>
            Assert.True(ValidationAttributes.IsMatch(element.Value), $"Missing validation attributes in {file}: {element.Value}"));
    }

    [Fact]
    public void GuardRejectsANewControlThatBypassesValidation()
    {
        const string unprotected = """<input type="text" @oninput="args => Update(args)" />""";
        const string protectedInput = """<input @attributes='validation.Attributes("form-control")' />""";
        Assert.DoesNotMatch(ValidationAttributes, Assert.Single(EditableElements.Matches(unprotected).Cast<Match>()).Value);
        Assert.Matches(ValidationAttributes, Assert.Single(EditableElements.Matches(protectedInput).Cast<Match>()).Value);
    }
}
