#nullable enable

using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using TenderTool.Application;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Application.Schemes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests;
using TenderTool.Tests.Progress;
using TenderTool.Tests.Schemes;
using TenderTool.Web.Navigation;

namespace TenderTool.Tests.Navigation;

#pragma warning disable BL0006
internal sealed class EditorNavigationFixture : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly FixtureRenderer _renderer;
    private readonly Dictionary<Type, IComponent> _components = [];
    private readonly CapturingActivator _activator;

    private EditorNavigationFixture(
        ServiceProvider provider,
        IServiceScope scope,
        FixtureRenderer renderer,
        CapturingActivator activator,
        FakeJavaScript javaScript,
        CountingRepository repository,
        TestNavigationManager navigation)
    {
        _provider = provider;
        _scope = scope;
        _renderer = renderer;
        _activator = activator;
        JavaScript = javaScript;
        Repository = repository;
        Navigation = navigation;
    }

    public IServiceProvider Services => _scope.ServiceProvider;
    public AppState State => Services.GetRequiredService<AppState>();
    public FakeJavaScript JavaScript { get; }
    public CountingRepository Repository { get; }
    public TestNavigationManager Navigation { get; }

    public static async Task<EditorNavigationFixture> CreateAsync(bool withOrb = false)
    {
        var javaScript = new FakeJavaScript();
        var repository = new CountingRepository();
        var activator = new CapturingActivator();
        var navigation = new TestNavigationManager();
        var services = new ServiceCollection().AddLogging().AddTenderToolApplication();
        services.AddScoped<TenderTool.Web.Validation.ValidationState>();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        if (withOrb)
        {
            var root = TestRepositoryRoot.Find();
            services.AddSingleton(new OrbMasterData(
                await LocalOrbReferenceData.LoadAsync(
                    TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), root)));
        }
        services.AddSingleton<ISchemeReferenceData>(new SchemeEditorReferenceData());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new AutosaveDatabaseOptions { DatabasePath = "test" });
        services.AddSingleton<IJSRuntime>(javaScript);
        services.AddSingleton<NavigationManager>(navigation);
        services.AddSingleton<IAutosaveRepository>(repository);
        services.AddScoped<LocalAutosaveSession>();
        services.AddScoped<EditorNavigationGuard>();
        services.AddScoped<EditorInputCommitter>();
        services.AddScoped<ShellStateNotifier>();
        services.AddSingleton<IComponentActivator>(activator);
        var provider = services.BuildServiceProvider(validateScopes: true);
        var scope = provider.CreateScope();
        activator.Services = scope.ServiceProvider;
        var renderer = new FixtureRenderer(scope.ServiceProvider,
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        var fixture = new EditorNavigationFixture(
            provider, scope, renderer, activator, javaScript, repository, navigation);
        await fixture.RenderAsync<EditorNavigationBoundary>();
        return fixture;
    }

    public async Task RenderAsync<T>() where T : IComponent
    {
        var component = ActivatorUtilities.CreateInstance<T>(Services);
        foreach (var property in typeof(T).GetProperties(
                     BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (property.GetCustomAttribute<InjectAttribute>() is not null)
            {
                property.SetValue(component, Services.GetRequiredService(property.PropertyType));
            }
        }

        _components[typeof(T)] = component;
        await _renderer.RenderAsync(component);
    }

    public T Component<T>() where T : IComponent =>
        (T)(_components.TryGetValue(typeof(T), out var component)
            ? component : _activator.Components[typeof(T)]);

    public IEnumerable<T> Components<T>() where T : IComponent =>
        _activator.AllComponents.OfType<T>();

    public Task<bool> NavigateAsync(string target, bool isIntercepted = true) =>
        _renderer.Dispatcher.InvokeAsync(() => Navigation.TryNavigateAsync(target, isIntercepted));

    public Task DispatchAsync(Func<Task> action) => _renderer.Dispatcher.InvokeAsync(action);

    public static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(target, value);

    public static Task Call(object target, string name, params object[] arguments) =>
        (Task)target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(target, arguments)!;

    public async ValueTask DisposeAsync()
    {
        await _renderer.DisposeAsync();
        _scope.Dispose();
        await _provider.DisposeAsync();
    }

    private sealed class FixtureRenderer(IServiceProvider services, ILoggerFactory loggerFactory)
        : Renderer(services, loggerFactory)
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public Task RenderAsync(IComponent component) => Dispatcher.InvokeAsync(async () =>
            await RenderRootComponentAsync(AssignRootComponentId(component), ParameterView.Empty));

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        protected override void HandleException(Exception exception) =>
            ExceptionDispatchInfo.Capture(exception).Throw();
    }

    private sealed class CapturingActivator : IComponentActivator
    {
        public IServiceProvider Services { get; set; } = default!;
        public Dictionary<Type, IComponent> Components { get; } = [];
        public List<IComponent> AllComponents { get; } = [];

        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)ActivatorUtilities.CreateInstance(Services, componentType);
            Components[componentType] = component;
            AllComponents.Add(component);
            return component;
        }
        #pragma warning restore BL0006
    }

    internal sealed class FakeJavaScript : IJSRuntime, IJSObjectReference
    {
        public Func<Task>? OnFlush { get; set; }
        public bool InvalidInput { get; set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "import")
            {
                return (TValue)(object)this;
            }

            if (identifier == "flushActiveEdit" && OnFlush is { } flush)
            {
                OnFlush = null;
                await flush();
            }

            if (identifier == "flushActiveEdit")
            {
                return (TValue)(object)!InvalidInput;
            }

            return default!;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    internal sealed class CountingRepository : IAutosaveRepository
    {
        public int Writes { get; private set; }
        public bool Fail { get; set; }
        public Func<Task>? BeforeSave { get; set; }
        public StatePersistence? SnapshotPersistence { get; set; }
        public byte[]? Snapshot { get; private set; }

        public async Task<AutosaveEntry> SaveAsync(
            AutosaveWrite write, CancellationToken cancellationToken = default)
        {
            Writes++;
            if (BeforeSave is { } beforeSave)
            {
                await beforeSave();
            }

            if (Fail)
            {
                throw new AutosaveException("Synthetic failure");
            }

            if (SnapshotPersistence is { } persistence)
                Snapshot = await persistence.SaveStateBytesAsync(write.State, cancellationToken);
            return new AutosaveEntry(write.WorkspaceId, Writes, DateTimeOffset.UnixEpoch);
        }

        public Task ReleaseAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<AppState> LoadAsync(
            AutosaveEntry entry, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ClearAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AutosaveEntry>> ListRecoverableAsync(
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
