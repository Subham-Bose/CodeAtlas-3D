using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// Architectural roles understood by the frontend.
    /// </summary>
    public static class ComponentRoles
    {
        public const string Endpoint = "endpoint";
        public const string Service = "service";
        public const string Repository = "repository";
        public const string Infrastructure = "infrastructure";
        public const string Model = "model";
    }

    public sealed record ComponentRole(string Role, string Detail);

    /// <summary>
    /// Name-based symbol checks. They compare metadata names rather than resolved types so
    /// they keep working when a project's packages are not restored or a framework
    /// assembly could not be loaded.
    /// </summary>
    internal static class SymbolHelpers
    {
        /// <summary>
        /// True when the type or one of its base classes has the given name
        /// (optionally restricted to a namespace prefix).
        /// </summary>
        public static bool InheritsFrom(
            this INamedTypeSymbol symbol,
            string typeName,
            string? namespacePrefix = null)
        {
            for (var current = symbol.BaseType; current is not null; current = current.BaseType)
            {
                if (current.Name == typeName &&
                    (namespacePrefix is null || NamespaceOf(current).StartsWith(namespacePrefix, StringComparison.Ordinal)))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool InheritsFromAny(this INamedTypeSymbol symbol, params string[] typeNames)
        {
            for (var current = symbol.BaseType; current is not null; current = current.BaseType)
            {
                if (typeNames.Contains(current.Name))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool ImplementsInterface(this INamedTypeSymbol symbol, params string[] interfaceNames)
        {
            return symbol.AllInterfaces.Any(i => interfaceNames.Contains(i.Name));
        }

        /// <summary>
        /// True when the symbol (or, for types, any base type) carries an attribute with the
        /// given short name. "ApiController" matches ApiControllerAttribute and ApiController.
        /// </summary>
        public static bool HasAttribute(this ISymbol symbol, params string[] shortNames)
        {
            if (symbol.GetAttributes().Any(a => MatchesAttribute(a, shortNames)))
            {
                return true;
            }

            if (symbol is INamedTypeSymbol type)
            {
                for (var current = type.BaseType; current is not null; current = current.BaseType)
                {
                    if (current.GetAttributes().Any(a => MatchesAttribute(a, shortNames)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool MatchesAttribute(AttributeData attribute, params string[] shortNames)
        {
            var name = attribute.AttributeClass?.Name;

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            var shortName = name.EndsWith("Attribute", StringComparison.Ordinal)
                ? name[..^"Attribute".Length]
                : name;

            return shortNames.Contains(shortName) || shortNames.Contains(name);
        }

        public static string NamespaceOf(ISymbol symbol)
        {
            return symbol.ContainingNamespace is { IsGlobalNamespace: false } ns
                ? ns.ToDisplayString()
                : string.Empty;
        }
    }
}
