using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// Recognises types that only carry data or configuration (DTOs, entities, options,
    /// exceptions, attributes, enums) so the graph can keep them out of the architecture view.
    /// </summary>
    internal static class ModelAnalyzer
    {
        public static ComponentRole? TryClassify(INamedTypeSymbol symbol)
        {
            switch (symbol.TypeKind)
            {
                case TypeKind.Enum:
                    return new ComponentRole(ComponentRoles.Model, "Enum");
                case TypeKind.Interface:
                case TypeKind.Delegate:
                    return null;
            }

            if (symbol.InheritsFrom("Exception", "System"))
            {
                return new ComponentRole(ComponentRoles.Model, "Exception");
            }

            if (symbol.InheritsFrom("Attribute", "System"))
            {
                return new ComponentRole(ComponentRoles.Model, "Attribute");
            }

            if (symbol.IsStatic)
            {
                return null;
            }

            if (symbol.Name.EndsWith("Options", StringComparison.Ordinal) ||
                symbol.Name.EndsWith("Settings", StringComparison.Ordinal))
            {
                return new ComponentRole(ComponentRoles.Model, "Options");
            }

            if (symbol.HasAttribute("Table", "Owned", "Keyless", "DataContract", "ProtoContract", "MessagePackObject"))
            {
                return new ComponentRole(ComponentRoles.Model, "Data model");
            }

            if (IsDataShape(symbol))
            {
                return new ComponentRole(
                    ComponentRoles.Model,
                    symbol.IsRecord ? "Record" : "Data model");
            }

            return null;
        }

        /// <summary>
        /// A type with properties and no behaviour: no methods besides accessors, constructors
        /// and the compiler-generated record members, and no injected services.
        /// </summary>
        private static bool IsDataShape(INamedTypeSymbol symbol)
        {
            var members = symbol.GetMembers();

            var hasProperties = members.OfType<IPropertySymbol>().Any(p => !p.IsStatic) ||
                                members.OfType<IFieldSymbol>().Any(f => !f.IsStatic && !f.IsImplicitlyDeclared && f.DeclaredAccessibility == Accessibility.Public);

            if (!hasProperties)
            {
                return false;
            }

            // Compiler-generated record members are implicitly declared, so they are ignored.
            var hasBehaviour = members
                .OfType<IMethodSymbol>()
                .Any(m => !m.IsImplicitlyDeclared &&
                          m.MethodKind == MethodKind.Ordinary &&
                          !IsObjectOverride(m));

            if (hasBehaviour)
            {
                return false;
            }

            var takesServices = symbol.InstanceConstructors.Any(c =>
                c.Parameters.Any(p => p.Type.TypeKind == TypeKind.Interface));

            return !takesServices;
        }

        private static bool IsObjectOverride(IMethodSymbol method)
        {
            return method.IsOverride &&
                   method.Name is "ToString" or "Equals" or "GetHashCode";
        }
    }
}
