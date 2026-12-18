using CodeAtlas.Application.Analyzers;
using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Services
{
    /// <summary>
    /// Decides the architectural role of a type from its base types, interfaces and
    /// attributes. Returns null when nothing is recognised; the frontend then falls back
    /// to naming conventions (…Service, …Repository, …Controller).
    /// </summary>
    internal static class ComponentClassifier
    {
        public static ComponentRole? Classify(INamedTypeSymbol symbol)
        {
            if (symbol.TypeKind == TypeKind.Interface)
            {
                return null;
            }

            return ControllerAnalyzer.TryClassify(symbol)
                   ?? EndpointAnalyzer.TryClassify(symbol)
                   ?? ClassifyByContract(symbol)
                   ?? ModelAnalyzer.TryClassify(symbol);
        }

        private static ComponentRole? ClassifyByContract(INamedTypeSymbol symbol)
        {
            if (symbol.TypeKind != TypeKind.Class || symbol.IsStatic)
            {
                return null;
            }

            if (symbol.InheritsFrom("DbContext") || symbol.InheritsFromAny("IdentityDbContext", "IdentityUserContext", "ObjectContext"))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "Database context");
            }

            if (symbol.InheritsFrom("BackgroundService") || symbol.ImplementsInterface("IHostedService"))
            {
                return new ComponentRole(ComponentRoles.Service, "Background worker");
            }

            if (symbol.ImplementsInterface("IJob"))
            {
                return new ComponentRole(ComponentRoles.Service, "Scheduled job");
            }

            if (symbol.AllInterfaces.Any(i => i.Name.StartsWith("IRepository", StringComparison.Ordinal) ||
                                              i.Name.EndsWith("Repository", StringComparison.Ordinal)))
            {
                return new ComponentRole(ComponentRoles.Repository, "Repository");
            }

            if (symbol.ImplementsInterface("IRequestHandler", "INotificationHandler", "IStreamRequestHandler",
                                           "ICommandHandler", "IQueryHandler"))
            {
                return new ComponentRole(ComponentRoles.Service, "Request handler");
            }

            if (symbol.ImplementsInterface("IConsumer", "IHandleMessages", "IMessageHandler"))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "Message consumer");
            }

            if (symbol.ImplementsInterface("IMiddleware", "IFunctionsWorkerMiddleware") || IsConventionalMiddleware(symbol))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "Middleware");
            }

            if (symbol.ImplementsInterface("IActionFilter", "IAsyncActionFilter", "IExceptionFilter",
                                           "IAsyncExceptionFilter", "IAuthorizationFilter", "IAsyncAuthorizationFilter",
                                           "IResultFilter", "IAsyncResultFilter", "IEndpointFilter"))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "Filter");
            }

            if (symbol.ImplementsInterface("IAuthorizationHandler") || symbol.InheritsFrom("AuthenticationHandler"))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "Auth handler");
            }

            if (symbol.InheritsFrom("DelegatingHandler"))
            {
                return new ComponentRole(ComponentRoles.Infrastructure, "HTTP message handler");
            }

            return null;
        }

        /// <summary>
        /// ASP.NET Core convention-based middleware: a RequestDelegate constructor parameter
        /// and an Invoke / InvokeAsync method taking HttpContext.
        /// </summary>
        private static bool IsConventionalMiddleware(INamedTypeSymbol symbol)
        {
            var takesNext = symbol.InstanceConstructors.Any(c =>
                c.Parameters.Any(p => p.Type.Name == "RequestDelegate"));

            if (!takesNext)
            {
                return false;
            }

            return symbol.GetMembers()
                .OfType<IMethodSymbol>()
                .Any(m => m.Name is "Invoke" or "InvokeAsync" &&
                          m.Parameters.FirstOrDefault()?.Type.Name == "HttpContext");
        }
    }
}
