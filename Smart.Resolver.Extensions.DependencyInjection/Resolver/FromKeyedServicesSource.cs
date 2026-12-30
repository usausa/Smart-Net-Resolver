namespace Smart.Resolver;

using System.Reflection;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver.Keys;

#pragma warning disable CA1812
internal sealed class FromKeyedServicesSource : IKeySource
{
    public object? GetValue(ICustomAttributeProvider provider)
    {
        var attributes = provider.GetCustomAttributes(typeof(FromKeyedServicesAttribute), false);
        if (attributes.Length == 0)
        {
            return null;
        }

        var attribute = (FromKeyedServicesAttribute)attributes[0];
        return attribute.LookupMode == ServiceKeyLookupMode.InheritKey ? InheritKeyMarker.Instance : attribute.Key;
    }
}
#pragma warning restore CA1812
