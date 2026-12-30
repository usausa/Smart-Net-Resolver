namespace Smart.Resolver.Providers;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

using Smart.ComponentModel;
using Smart.Resolver.Attributes;
using Smart.Resolver.Bindings;
using Smart.Resolver.Builders;
using Smart.Resolver.Helpers;
using Smart.Resolver.Injectors;
using Smart.Resolver.Keys;
using Smart.Resolver.Processors;

public sealed class StandardProvider : IProvider
{
    private readonly IInjector[] injectors;

    private readonly IProcessor[] processors;

    private readonly IKeySource[] keySources;

    private readonly IFactoryBuilder builder;

    [DynamicallyAccessedMembers(LinkerFlags.Binding)]
    private readonly Type type;

    public Type TargetType { get; }

    public DisposalTracking DisposalTracking => DisposalTracking.ByType;

    public StandardProvider(
        [DynamicallyAccessedMembers(LinkerFlags.Binding)] Type type,
        ComponentContainer components)
    {
        this.type = type;
        TargetType = type;
        injectors = [.. components.GetAll<IInjector>()];
        processors = [.. components.GetAll<IProcessor>()];
        keySources = [.. components.GetAll<IKeySource>()];
        builder = components.Get<IFactoryBuilder>();
    }

    public Func<IResolver, object>? CreateFactory(IKernel kernel, Binding binding, object? key)
    {
        var constructors = CreateConstructorMetadata();
        if (constructors.Length == 0)
        {
            if (binding.Optional)
            {
                return null;
            }

            throw new InvalidOperationException(
                String.Format(CultureInfo.InvariantCulture, "No constructor available. type = {0}", TargetType.Name));
        }

        foreach (var constructor in constructors)
        {
            var match = true;
            var argumentFactories = new List<Func<IResolver, object?>>(constructor.Parameters.Length);
            var argumentConstants = new List<object?>(constructor.Parameters.Length);

            foreach (var parameter in constructor.Parameters)
            {
                var pi = parameter.Parameter;

                // Constructor argument
                var argument = binding.ConstructorArguments.GetParameter(pi.Name!);
                if (argument is not null)
                {
                    argumentFactories.Add(argument.Resolve);
                    argumentConstants.Add(null);
                    continue;
                }

                var isServiceKey = ReferenceEquals(parameter.ResolveBy, ServiceKeyMarker.Instance);
                if (isServiceKey && (key is not null))
                {
                    if ((pi.ParameterType != typeof(object)) && (pi.ParameterType != key.GetType()))
                    {
                        throw new InvalidOperationException(
                            String.Format(CultureInfo.InvariantCulture, "Key type unmatched. type = {0}, parameter = {1}, key = {2}", TargetType.Name, pi.Name, key));
                    }

                    argumentFactories.Add(_ => key);
                    argumentConstants.Add(key);
                    continue;
                }

                var resolveBy = isServiceKey || ReferenceEquals(parameter.ResolveBy, InheritKeyMarker.Instance) ? key : parameter.ResolveBy;

                // Resolve
                if (kernel.TryResolveFactory(pi.ParameterType, resolveBy, out var factory))
                {
                    kernel.TryResolveConstant(pi.ParameterType, resolveBy, out var constant);
                    argumentFactories.Add(factory);
                    argumentConstants.Add(constant);
                    continue;
                }

                // Multiple
                if ((parameter.ElementType is not null) &&
                    kernel.TryResolveFactories(parameter.ElementType, resolveBy, out var factories))
                {
                    var arrayFactory = builder.CreateArrayFactory(parameter.ElementType, factories);
                    argumentFactories.Add(arrayFactory);
                    argumentConstants.Add(null);
                    continue;
                }

                // DefaultValue
                if (pi.HasDefaultValue)
                {
                    var defaultValue = GetDefaultValue(pi);
                    argumentFactories.Add(_ => defaultValue);
                    argumentConstants.Add(defaultValue);
                    continue;
                }

                match = false;
                break;
            }

            if (match)
            {
                var actions = CreateActions(binding);
                return builder.CreateFactory(constructor.Constructor, [.. argumentFactories], [.. argumentConstants], actions);
            }
        }

        if (binding.Optional)
        {
            return null;
        }

        throw new InvalidOperationException(
        String.Format(CultureInfo.InvariantCulture, "Constructor parameter unresolved. type = {0}", TargetType.Name));
    }

    //--------------------------------------------------------------------------------
    // Helpers
    //--------------------------------------------------------------------------------

    private static object? GetDefaultValue(ParameterInfo parameter)
    {
        var value = parameter.DefaultValue;
        if (value is null)
        {
            return parameter.ParameterType.GetDefaultValue();
        }

        var underlyingType = Nullable.GetUnderlyingType(parameter.ParameterType);
        return underlyingType is { IsEnum: true } ? Enum.ToObject(underlyingType, value) : value;
    }

    private ConstructorMetadata[] CreateConstructorMetadata()
    {
        return type.GetConstructors()
            .Where(static c => !c.IsStatic)
            .OrderByDescending(static c => c.IsInjectDefined() ? 1 : 0)
            .ThenByDescending(static c => c.GetParameters().Length)
            .ThenByDescending(static c => c.GetParameters().Count(static p => p.HasDefaultValue))
            .Select(c => new ConstructorMetadata(
                c,
                c.GetParameters().Select(p => new ParameterMetadata(p, KeySourceHelper.GetValue(p, keySources))).ToArray()))
            .ToArray();
    }

    private Action<IResolver, object>[] CreateActions(Binding binding)
    {
        var targetInjectors = injectors
            .Select(x => x.CreateInjector(type, binding));
        var targetProcessors = processors
            .OrderByDescending(static x => x.Order)
            .Select(x => x.CreateProcessor(TargetType));
        return targetInjectors.Concat(targetProcessors).Where(static x => x is not null).ToArray()!;
    }

    //--------------------------------------------------------------------------------
    // Metadata
    //--------------------------------------------------------------------------------

    private sealed class ConstructorMetadata
    {
        public ConstructorInfo Constructor { get; }

        public ParameterMetadata[] Parameters { get; }

        public ConstructorMetadata(ConstructorInfo ci, ParameterMetadata[] parameters)
        {
            Constructor = ci;
            Parameters = parameters;
        }
    }

    private sealed class ParameterMetadata
    {
        public ParameterInfo Parameter { get; }

        public Type? ElementType { get; }

        public object? ResolveBy { get; }

        public ParameterMetadata(ParameterInfo pi, object? resolveBy)
        {
            Parameter = pi;
            ElementType = TypeHelper.GetEnumerableElementType(pi.ParameterType);
            ResolveBy = resolveBy;
        }
    }
}
