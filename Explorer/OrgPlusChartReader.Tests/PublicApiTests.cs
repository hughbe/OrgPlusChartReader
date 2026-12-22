using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace OrgPlusChartReader.Tests;

/// <summary>What the package promises its users: the layout engine is public, but marked as unsupported.</summary>
public class PublicApiTests
{
    private static readonly Type[] s_types = typeof(OrganizationChart).Assembly.GetExportedTypes();

    private static bool IsExperimental(MemberInfo member) => member.GetCustomAttribute<ExperimentalAttribute>() is not null
        || (member.DeclaringType is { } outer && IsExperimental(outer));

    [Fact]
    public void TheLayoutEngine_IsExperimental()
    {
        Assert.All(s_types.Where(t => t.Namespace == "OrgPlusChartReader.Rendering.Layout"),
            t => Assert.True(IsExperimental(t), t.FullName));
        Assert.All(s_types.Where(t => t.Namespace != "OrgPlusChartReader.Rendering.Layout"),
            t => Assert.False(IsExperimental(t), t.FullName));
    }

    /// <summary>A supported member never takes or gives an unsupported type, so using it never brings the diagnostic.</summary>
    [Fact]
    public void SupportedMembers_DoNotShowTheLayoutEngine()
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var shown = from type in s_types
                    where !IsExperimental(type)
                    from member in type.GetMembers(Declared)
                    where !IsExperimental(member) && !(member is MethodInfo { IsSpecialName: true })
                    from used in Uses(member)
                    where IsExperimental(used)
                    select $"{type.Name}.{member.Name}: {used.Name}";
        Assert.Empty(shown);

        static IEnumerable<Type> Uses(MemberInfo member) => (member switch
        {
            MethodInfo m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType),
            ConstructorInfo c => c.GetParameters().Select(p => p.ParameterType),
            PropertyInfo p => [p.PropertyType],
            FieldInfo f => [f.FieldType],
            _ => Enumerable.Empty<Type>(),
        }).SelectMany(Parts);

        static IEnumerable<Type> Parts(Type type) => type.HasElementType ? Parts(type.GetElementType()!)
            : type.IsGenericType ? type.GetGenericArguments().SelectMany(Parts).Append(type) : [type];
    }
}
