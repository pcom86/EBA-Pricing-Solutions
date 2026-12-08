#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Web.Navigation;

namespace TenderTool.Tests.Navigation;

public sealed class EditorNavigationGuardTests
{
    [Fact]
    public async Task NoOwnerAndCleanOwnerAllowLeaving()
    {
        var guard = CreateGuard();
        Assert.True(await guard.CanLeaveAsync());
        var calls = 0;
        using var registration = guard.Register(() =>
        {
            calls++;
            return Task.FromResult(true);
        });

        Assert.True(await guard.CanLeaveAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ConcurrentAttemptsShareOneFlush()
    {
        var guard = CreateGuard();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var registration = guard.Register(() =>
        {
            calls++;
            started.TrySetResult();
            return finish.Task;
        });

        var first = guard.CanLeaveAsync();
        await started.Task;
        var second = guard.CanLeaveAsync();
        Assert.Equal(1, calls);
        finish.SetResult(true);
        Assert.True(await first);
        Assert.True(await second);
    }

    [Fact]
    public async Task RejectionAndUnexpectedExceptionBlockLeaving()
    {
        var guard = CreateGuard();
        using (guard.Register(() => Task.FromResult(false)))
            Assert.False(await guard.CanLeaveAsync());
        using (guard.Register(() => throw new InvalidOperationException("Synthetic failure")))
            Assert.False(await guard.CanLeaveAsync());
    }

    [Fact]
    public async Task NewOwnerReplacesOldOwnerAndOldDisposalCannotRemoveIt()
    {
        var guard = CreateGuard();
        var oldCalls = 0;
        var old = guard.Register(() =>
        {
            oldCalls++;
            return Task.FromResult(false);
        });
        var currentCalls = 0;
        using var current = guard.Register(() =>
        {
            currentCalls++;
            return Task.FromResult(true);
        });
        old.Dispose();

        Assert.True(await guard.CanLeaveAsync());
        Assert.Equal(0, oldCalls);
        Assert.Equal(1, currentCalls);
        current.Dispose();
        Assert.True(await guard.CanLeaveAsync());
        Assert.Equal(1, currentCalls);
    }

    [Fact]
    public async Task ReplacingOwnerDuringFlushBlocksTheStaleAttempt()
    {
        var guard = CreateGuard();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var old = guard.Register(() =>
        {
            started.SetResult();
            return finish.Task;
        });
        var attempt = guard.CanLeaveAsync();
        await started.Task;
        using var current = guard.Register(() => Task.FromResult(true));
        finish.SetResult(true);

        Assert.False(await attempt);
        Assert.True(await guard.CanLeaveAsync());
    }

    [Fact]
    public async Task RegistrationsAreScopedAndInfrastructureDoesNotSave()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddScoped<EditorNavigationGuard>()
            .BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var one = first.ServiceProvider.GetRequiredService<EditorNavigationGuard>();
        var two = second.ServiceProvider.GetRequiredService<EditorNavigationGuard>();
        using var registration = one.Register(() => Task.FromResult(false));

        Assert.False(await one.CanLeaveAsync());
        Assert.True(await two.CanLeaveAsync());
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task GuardCanMediateExistingQuoteSwitch(bool mayLeave, int expectedSwitches)
    {
        var state = new AppState();
        state.AddQuote();
        state.SetActive(0);
        var quotes = new QuoteService(state);
        var guard = CreateGuard();
        var flushes = 0;
        var switches = 0;
        using var registration = guard.Register(() =>
        {
            flushes++;
            return Task.FromResult(mayLeave);
        });

        if (await guard.CanLeaveAsync())
        {
            switches++;
            Assert.True(quotes.TrySwitchQuote(1).Succeeded);
        }

        Assert.Equal(1, flushes);
        Assert.Equal(expectedSwitches, switches);
        Assert.Equal(expectedSwitches, quotes.ActiveIndex);
    }

    private static EditorNavigationGuard CreateGuard() =>
        new(NullLogger<EditorNavigationGuard>.Instance);
}
