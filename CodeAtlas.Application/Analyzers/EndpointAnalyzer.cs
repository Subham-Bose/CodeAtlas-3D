using Microsoft.CodeAnalysis;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// Recognises entry points other than controllers: Azure Functions (isolated worker and
    /// in-process), SignalR hubs, Razor Pages, Blazor components, gRPC services,
    /// FastEndpoints, Carter modules and WCF services.
    /// </summary>
    internal static class EndpointAnalyzer
    {
        public static ComponentRole? TryClassify(INamedTypeSymbol symbol)
        {
            if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract)
            {
                return null;
            }

            var functionRole = TryClassifyAzureFunction(symbol);

            if (functionRole is not null)
            {
                return functionRole;
            }

            if (symbol.InheritsFrom("Hub"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "SignalR hub");
            }

            if (symbol.InheritsFrom("PageModel"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "Razor Page");
            }

            if (symbol.InheritsFrom("ComponentBase") || symbol.InheritsFrom("LayoutComponentBase"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "Blazor component");
            }

            // gRPC: generated base classes are nested in a static class marked with BindServiceMethod.
            if (symbol.BaseType is { ContainingType: { } grpcContainer } &&
                grpcContainer.HasAttribute("BindServiceMethod"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "gRPC service");
            }

            if (symbol.BaseType is { ContainingType: { } legacyGrpcContainer } &&
                symbol.BaseType.Name.EndsWith("Base", StringComparison.Ordinal) &&
                legacyGrpcContainer.GetMembers("BindService").Any())
            {
                return new ComponentRole(ComponentRoles.Endpoint, "gRPC service");
            }

            if (symbol.InheritsFromAny("Endpoint", "EndpointWithoutRequest", "EndpointWithoutResponse") &&
                symbol.ImplementsInterface("IEndpoint"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "FastEndpoints endpoint");
            }

            if (symbol.ImplementsInterface("ICarterModule"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "Carter module");
            }

            if (symbol.AllInterfaces.Any(i => i.HasAttribute("ServiceContract")) ||
                symbol.HasAttribute("ServiceContract"))
            {
                return new ComponentRole(ComponentRoles.Endpoint, "WCF service");
            }

            return null;
        }

        /// <summary>
        /// A class is an Azure Functions class when at least one method has [Function]
        /// (isolated worker) or [FunctionName] (in-process). The detail lists the trigger
        /// kinds, e.g. "Azure Functions (HTTP, Timer)".
        /// </summary>
        private static ComponentRole? TryClassifyAzureFunction(INamedTypeSymbol symbol)
        {
            var functionMethods = symbol
                .GetMembers()
                .OfType<IMethodSymbol>()
                .Where(m => m.HasAttribute("Function", "FunctionName"))
                .ToList();

            if (functionMethods.Count == 0)
            {
                return null;
            }

            var triggers = functionMethods
                .SelectMany(m => m.Parameters)
                .SelectMany(p => p.GetAttributes())
                .Select(a => a.AttributeClass?.Name ?? string.Empty)
                .Where(n => n.Contains("Trigger", StringComparison.Ordinal))
                .Select(DescribeTrigger)
                .Distinct()
                .OrderBy(n => n)
                .ToList();

            var label = functionMethods.Count == 1 ? "Azure Function" : $"Azure Functions ×{functionMethods.Count}";

            return new ComponentRole(
                ComponentRoles.Endpoint,
                triggers.Count > 0 ? $"{label} ({string.Join(", ", triggers)})" : label);
        }

        private static string DescribeTrigger(string attributeName)
        {
            var name = attributeName
                .Replace("Attribute", string.Empty, StringComparison.Ordinal)
                .Replace("Trigger", string.Empty, StringComparison.Ordinal);

            return name switch
            {
                "Http" => "HTTP",
                "CosmosDB" => "Cosmos DB",
                "ServiceBus" => "Service Bus",
                "EventHub" => "Event Hub",
                "EventGrid" => "Event Grid",
                "Orchestration" => "Durable orchestrator",
                "Activity" => "Durable activity",
                "Entity" => "Durable entity",
                "" => "Trigger",
                _ => name,
            };
        }
    }
}
