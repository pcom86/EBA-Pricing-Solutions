#nullable enable

namespace TenderTool.Domain.Rules;

public sealed class MemberChoiceOptions
{
    public MemberChoiceOptions(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        Genders = masterData.Options("MEMBER_GENDER").AsReadOnly();
        Statuses = masterData.Options("MEMBER_STATUS").AsReadOnly();
        var judgement = new List<string> { string.Empty };
        judgement.AddRange(masterData.Options("MEMBER_JUDGEMENT"));
        Judgements = judgement.AsReadOnly();
    }

    public IReadOnlyList<string> Genders { get; }
    public IReadOnlyList<string> Statuses { get; }
    public IReadOnlyList<string> Judgements { get; }
}
