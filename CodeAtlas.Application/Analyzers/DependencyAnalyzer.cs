using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// Finds the services a type depends on:
    /// constructor parameters (including primary constructors),
    /// [FromServices] / [FromKeyedServices] action and function parameters,
    /// and [Inject] properties (Blazor).
    /// Wrapped dependencies such as IEnumerable&lt;IFoo&gt;, Lazy&lt;IFoo&gt;, Func&lt;IFoo&gt;,
    /// IOptions&lt;FooOptions&gt; or IFoo[] are unwrapped to IFoo.
    /// </summary>
    internal static class DependencyAnalyzer
    {
        private const int MaxUnwrapDepth = 4;

        // Generic types whose type argument is a category or marker, not a dependency
        // (ILogger<OrderService> does not make OrderService a dependency).
        private static readonly string[] MarkerGenericTypes =
        {
            "ILogger",
            "IStringLocalizer",
            "IHtmlLocalizer",
        };

        private static readonly string[] ServiceParameterAttributes =
        {
            "FromServices",
            "FromKeyedServices",
            "Inject",
        };

        public static IEnumerable<INamedTypeSymbol> GetDependencies(
            INamedTypeSymbol symbol,
            Func<INamedTypeSymbol, bool> isKnownType)
        {
            var result = new List<INamedTypeSymbol>();

            foreach (var constructor in symbol.InstanceConstructors)
            {
                if (constructor.IsImplicitlyDeclared && constructor.Parameters.Length == 0)
                {
                    continue;
                }

                foreach (var parameter in constructor.Parameters)
                {
                    Collect(parameter.Type, isKnownType, result, 0);
                }
            }

            foreach (var member in symbol.GetMembers())
            {
                switch (member)
                {
                    case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                        foreach (var parameter in method.Parameters)
                        {
                            if (parameter.HasAttribute(ServiceParameterAttributes))
                            {
                                Collect(parameter.Type, isKnownType, result, 0);
                            }
                        }

                        break;

                    case IPropertySymbol property when property.HasAttribute("Inject"):
                        Collect(property.Type, isKnownType, result, 0);
                        break;
                }
            }

            var self = symbol.OriginalDefinition;

            return result
                .Where(dependency => !SymbolEqualityComparer.Default.Equals(dependency, self))
                .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        }

        /// <summary>
        /// Collects source types from a parameter type, unwrapping arrays and generic
        /// wrappers whose definition is not part of the analysed code.
        /// </summary>
        public static void Collect(
            ITypeSymbol type,
            Func<INamedTypeSymbol, bool> isKnownType,
            List<INamedTypeSymbol> result,
            int depth)
        {
            if (depth > MaxUnwrapDepth)
            {
                return;
            }

            switch (type)
            {
                case IArrayTypeSymbol array:
                    Collect(array.ElementType, isKnownType, result, depth + 1);
                    return;

                case INamedTypeSymbol named:
                    var definition = named.OriginalDefinition;

                    if (isKnownType(definition))
                    {
                        result.Add(definition);
                        return;
                    }

                    if (MarkerGenericTypes.Contains(named.Name))
                    {
                        return;
                    }

                    // External generic wrapper (IEnumerable<T>, Lazy<T>, IOptions<T>, Func<T>,
                    // Task<T>, Nullable<T>...): look at its type arguments.
                    foreach (var argument in named.TypeArguments)
                    {
                        Collect(argument, isKnownType, result, depth + 1);
                    }

                    return;
            }
        }
    }
}
