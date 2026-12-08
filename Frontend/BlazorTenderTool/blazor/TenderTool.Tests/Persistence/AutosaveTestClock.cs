#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed class AutosaveTestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan duration) => _now += duration;
}
