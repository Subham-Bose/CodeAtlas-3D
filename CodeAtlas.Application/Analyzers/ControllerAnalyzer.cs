using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// Recognises MVC and Web API controllers in ASP.NET Core and in classic
    /// ASP.NET (System.Web.Mvc / System.Web.Http).
    /// </summary>
    internal static class ControllerAnalyzer
    {
        public static ComponentRole? TryClassify(INamedTypeSymbol symbol)
        {
            if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract || symbol.IsStatic)
            {
                return null;
            }

            if (symbol.HasAttribute("NonController"))
            {
                return null;
            }

            // Classic ASP.NET Web API 2.
            if (symbol.InheritsFrom("ApiController", "System.Web.Http"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "Web API controller (ASP.NET)");
            }

            var isApiController = symbol.HasAttribute("ApiController");

            // ASP.NET Core: Controller derives from ControllerBase.
            if (symbol.InheritsFrom("Controller"))
            {
                return new ComponentRole(
                    ComponentRoles.Endpoint,
                    isApiController ? "API controller" : "MVC controller");
            }

            if (symbol.InheritsFrom("ControllerBase") || isApiController || symbol.HasAttribute("Controller"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "API controller");
            }

            // POCO controllers discovered by naming convention.
            if (symbol.DeclaredAccessibility == Accessibility.Public &&
                symbol.Name.EndsWith("Controller", StringComparison.Ordinal))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "Controller");
            }

            return null;
        }
    }
}
