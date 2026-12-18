using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeAtlas.Application.Analyzers
{
    /// <summary>
    /// A route registered with app.MapGet / MapPost / ... in ASP.NET Core minimal APIs.
    /// </summary>
    internal sealed record MinimalApiEndpoint(
        string HttpMethod,
        string Route,
        IReadOnlyList<INamedTypeSymbol> Dependencies,
        INamedTypeSymbol? ContainingType,
        string FilePath,
        int Line);

    /// <summary>
    /// Finds minimal API routes and the services their handlers use.
    /// Route groups (MapGroup) are followed through chained calls and local variables.
    /// </summary>
    internal static class MinimalApiAnalyzer
    {
        private static readonly Dictionary<string, string> MapMethods = new(StringComparer.Ordinal)
        {
            ["MapGet"] = "GET",
            ["MapPost"] = "POST",
            ["MapPut"] = "PUT",
            ["MapDelete"] = "DELETE",
            ["MapPatch"] = "PATCH",
            ["MapMethods"] = "METHODS",
            ["Map"] = "ANY",
            ["MapFallback"] = "ANY",
        };

        // Binding sources that carry request data rather than services.
        private static readonly string[] RequestDataAttributes =
        {
            "FromBody", "FromRoute", "FromQuery", "FromHeader", "FromForm",
        };

        public static IReadOnlyList<MinimalApiEndpoint> Analyze(
            SyntaxNode root,
            SemanticModel semanticModel,
            string filePath,
            Func<INamedTypeSymbol, bool> isKnownType,
            CancellationToken cancellationToken)
        {
            var endpoints = new List<MinimalApiEndpoint>();

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
                {
                    continue;
                }

                var methodName = memberAccess.Name.Identifier.ValueText;

                if (!MapMethods.TryGetValue(methodName, out var httpMethod))
                {
                    continue;
                }

                var arguments = invocation.ArgumentList.Arguments;

                if (arguments.Count == 0 || !IsRouteBuilderCall(invocation, semanticModel, methodName, arguments, cancellationToken))
                {
                    continue;
                }

                var route = methodName == "MapFallback" && arguments.Count == 1
                    ? "{fallback}"
                    : ReadRoute(arguments[0].Expression, semanticModel);

                var prefix = ReadGroupPrefix(memberAccess.Expression, semanticModel, 0);
                var fullRoute = CombineRoutes(prefix, route);

                var handler = arguments[^1].Expression;
                var dependencies = new List<INamedTypeSymbol>();
                CollectHandlerDependencies(handler, semanticModel, isKnownType, dependencies, cancellationToken);

                var containingType = invocation
                    .Ancestors()
                    .OfType<TypeDeclarationSyntax>()
                    .Select(t => semanticModel.GetDeclaredSymbol(t, cancellationToken))
                    .OfType<INamedTypeSymbol>()
                    .FirstOrDefault();

                var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

                endpoints.Add(new MinimalApiEndpoint(
                    httpMethod,
                    fullRoute,
                    dependencies.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList(),
                    containingType,
                    filePath,
                    line));
            }

            return endpoints;
        }

        /// <summary>
        /// Confirms the call targets ASP.NET Core routing. When the semantic model cannot
        /// resolve the method (packages not restored), it accepts MapGet/MapPost/... with a
        /// string route and a handler, but not the very common name "Map".
        /// </summary>
        private static bool IsRouteBuilderCall(
            InvocationExpressionSyntax invocation,
            SemanticModel semanticModel,
            string methodName,
            SeparatedSyntaxList<ArgumentSyntax> arguments,
            CancellationToken cancellationToken)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(invocation, cancellationToken);
            var method = symbolInfo.Symbol as IMethodSymbol ??
                         symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();

            if (method is not null)
            {
                var ns = SymbolHelpers.NamespaceOf(method.ContainingType);
                return ns.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal);
            }

            if (methodName is "Map" or "MapFallback")
            {
                return false;
            }

            return arguments.Count >= 2 &&
                   arguments[0].Expression is LiteralExpressionSyntax literal &&
                   literal.IsKind(SyntaxKind.StringLiteralExpression);
        }

        private static string ReadRoute(ExpressionSyntax expression, SemanticModel semanticModel)
        {
            var constant = semanticModel.GetConstantValue(expression);

            if (constant is { HasValue: true, Value: string value })
            {
                return value;
            }

            return expression is LiteralExpressionSyntax literal
                ? literal.Token.ValueText
                : "{" + expression.ToString() + "}";
        }

        /// <summary>
        /// Reads prefixes from app.MapGroup("/api").MapGroup("/users").MapGet(...) and from
        /// var users = app.MapGroup("/users"); users.MapGet(...).
        /// </summary>
        private static string ReadGroupPrefix(ExpressionSyntax receiver, SemanticModel semanticModel, int depth)
        {
            if (depth > 6)
            {
                return string.Empty;
            }

            switch (receiver)
            {
                case InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax inner,
                } groupCall when inner.Name.Identifier.ValueText == "MapGroup" &&
                                 groupCall.ArgumentList.Arguments.Count > 0:
                    return CombineRoutes(
                        ReadGroupPrefix(inner.Expression, semanticModel, depth + 1),
                        ReadRoute(groupCall.ArgumentList.Arguments[0].Expression, semanticModel));

                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax chained }:
                    // e.g. app.MapGroup("/x").WithTags("x").MapGet(...)
                    return ReadGroupPrefix(chained.Expression, semanticModel, depth + 1);

                case IdentifierNameSyntax identifier:
                    var symbol = semanticModel.GetSymbolInfo(identifier).Symbol;

                    if (symbol is ILocalSymbol local)
                    {
                        var declarator = local.DeclaringSyntaxReferences
                            .Select(r => r.GetSyntax())
                            .OfType<VariableDeclaratorSyntax>()
                            .FirstOrDefault();

                        if (declarator?.Initializer?.Value is { } initializer)
                        {
                            return ReadGroupPrefix(initializer, semanticModel, depth + 1);
                        }
                    }

                    return string.Empty;

                default:
                    return string.Empty;
            }
        }

        private static string CombineRoutes(string prefix, string route)
        {
            if (string.IsNullOrEmpty(prefix))
            {
                return route.StartsWith('/') || route.StartsWith('{') ? route : "/" + route;
            }

            return "/" + string.Join(
                "/",
                new[] { prefix, route }
                    .Select(part => part.Trim('/'))
                    .Where(part => part.Length > 0));
        }

        private static void CollectHandlerDependencies(
            ExpressionSyntax handler,
            SemanticModel semanticModel,
            Func<INamedTypeSymbol, bool> isKnownType,
            List<INamedTypeSymbol> dependencies,
            CancellationToken cancellationToken)
        {
            IEnumerable<IParameterSymbol> parameters;

            switch (handler)
            {
                case LambdaExpressionSyntax lambda:
                    var lambdaSymbol = semanticModel.GetSymbolInfo(lambda, cancellationToken).Symbol as IMethodSymbol;
                    parameters = lambdaSymbol?.Parameters ?? Enumerable.Empty<IParameterSymbol>();
                    break;

                case AnonymousMethodExpressionSyntax anonymous:
                    var anonymousSymbol = semanticModel.GetSymbolInfo(anonymous, cancellationToken).Symbol as IMethodSymbol;
                    parameters = anonymousSymbol?.Parameters ?? Enumerable.Empty<IParameterSymbol>();
                    break;

                default:
                    // Method group: UserHandlers.GetUser or GetUser.
                    var info = semanticModel.GetSymbolInfo(handler, cancellationToken);
                    var method = info.Symbol as IMethodSymbol ??
                                 info.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();

                    if (method is null)
                    {
                        return;
                    }

                    if (isKnownType(method.ContainingType.OriginalDefinition))
                    {
                        dependencies.Add(method.ContainingType.OriginalDefinition);
                    }

                    parameters = method.Parameters;
                    break;
            }

            foreach (var parameter in parameters)
            {
                if (parameter.HasAttribute(RequestDataAttributes))
                {
                    continue;
                }

                DependencyAnalyzer.Collect(parameter.Type, isKnownType, dependencies, 0);
            }
        }
    }
}
