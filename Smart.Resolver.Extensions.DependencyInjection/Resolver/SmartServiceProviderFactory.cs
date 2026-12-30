namespace Smart.Resolver;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver.Handlers;
using Smart.Resolver.Keys;
using Smart.Resolver.Providers;

public sealed class SmartServiceProviderFactory : IServiceProviderFactory<ResolverConfig>
{
    private readonly Func<ResolverConfig> configFactory;

    public SmartServiceProviderOption Option { get; init; } = new();

    public SmartServiceProviderFactory()
        : this(static () => new ResolverConfig())
    {
    }

    public SmartServiceProviderFactory(ResolverConfig config)
        : this(() => config)
    {
    }

    public SmartServiceProviderFactory(Action<ResolverConfig> action)
        : this(() =>
        {
            var config = new ResolverConfig();
            action(config);
            return config;
        })
    {
    }

    private SmartServiceProviderFactory(Func<ResolverConfig> configFactory)
    {
        this.configFactory = configFactory;
    }

    public ResolverConfig CreateBuilder(IServiceCollection services)
    {
        var config = configFactory();
        config.Components.Remove<IKeySource, FromKeyedServicesSource>();
        config.Components.Remove<IKeySource, ServiceKeySource>();
        config.Components.Add<IKeySource, FromKeyedServicesSource>();
        config.Components.Add<IKeySource, ServiceKeySource>();

        config.Populate(services);

        config.Bind<IServiceScopeFactory>().To<SmartServiceScopeFactory>().InSingletonScope();
        config.Bind<IServiceProvider>().ToProvider(static _ => new CallbackProvider<IServiceProvider>(static r => new SmartResolverServiceProvider(r)) { DisposalTracking = DisposalTracking.Never }).InContainerScope();
        config.Bind<IServiceProviderIsService>().ToMethod(static r => new SmartServiceProviderIsService(r)).InSingletonScope();
        config.Bind<IServiceProviderIsKeyedService>().ToMethod(static r => new SmartServiceProviderIsService(r)).InSingletonScope();

        config.Components.Remove<IMissingHandler, OpenGenericMissingHandler>();
        config.Components.Remove<IMissingHandler, ArrayMissingHandler>();
        config.UseOpenGenericBinding();
        config.UseArrayBinding();
        config.UseOption(new ResolverOption { DisposalTracking = Option.DisposalTracking, RootScope = Option.RootScope });

        return config;
    }

    public IServiceProvider CreateServiceProvider(ResolverConfig containerBuilder)
    {
        var resolver = containerBuilder.ToResolver();
        return resolver.RootScope is { } rootScope ? new SmartRootScopeServiceProvider(resolver, rootScope) : new SmartServiceProvider(resolver);
    }
}
