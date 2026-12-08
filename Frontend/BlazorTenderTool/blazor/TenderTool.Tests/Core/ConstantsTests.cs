#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Tests.Core;

public sealed class ConstantsTests
{
    [Fact]
    public void MaxQuotesIsSix()
    {
        Assert.Equal(6, Constants.MAX_QUOTES);
    }

    [Fact]
    public void MaxCategoriesIsTwenty()
    {
        Assert.Equal(20, Constants.MAX_CATEGORIES);
    }

    [Fact]
    public void CategoryCodeRangeStartsAtOneThousandAndEndsAtOneThousandNineteen()
    {
        Assert.Equal(1000, Constants.FIRST_CATEGORY_CODE);
        Assert.Equal(
            1019,
            Constants.FIRST_CATEGORY_CODE + Constants.MAX_CATEGORIES - 1);
    }
}
