using System.Reflection;

namespace ComplianceWatch.Platform;

/// <summary>
/// One module per domain app (identity, library, proposals, watch, register, cases, ...), each
/// in Modules/&lt;Name&gt;/ with Contracts.cs (request and response records), Logic.cs (all
/// business rules, every write through Record()) and Endpoints.cs (routes and gates only).
/// A module registers its own services and routes, so adding one touches no shared file.
/// A module reads another module's tables through that module's logic and never writes them.
/// </summary>
public interface IModule
{
    /// <summary>Registers the module's logic classes and handlers.</summary>
    static abstract void AddServices(IServiceCollection services);

    /// <summary>Maps the module's routes under /api/v1.</summary>
    static abstract void MapEndpoints(RouteGroupBuilder api);
}

public static class ModuleCatalog
{
    private static readonly MethodInfo AddMethod = typeof(ModuleCatalog).GetMethod(nameof(Add), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo MapMethod = typeof(ModuleCatalog).GetMethod(nameof(Map), BindingFlags.NonPublic | BindingFlags.Static)!;

    public static IReadOnlyList<Type> All { get; } = typeof(IModule).Assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(t))
        .OrderBy(t => t.FullName, StringComparer.Ordinal)
        .ToList();

    public static void AddModules(this IServiceCollection services)
    {
        foreach (var module in All) AddMethod.MakeGenericMethod(module).Invoke(null, [services]);
    }

    public static void MapModules(this RouteGroupBuilder api)
    {
        foreach (var module in All) MapMethod.MakeGenericMethod(module).Invoke(null, [api]);
    }

    private static void Add<T>(IServiceCollection services) where T : IModule => T.AddServices(services);
    private static void Map<T>(RouteGroupBuilder api) where T : IModule => T.MapEndpoints(api);
}
