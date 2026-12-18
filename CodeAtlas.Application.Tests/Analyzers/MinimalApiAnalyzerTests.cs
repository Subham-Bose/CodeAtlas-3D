using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Analyzers
{
    public class MinimalApiAnalyzerTests
    {
        private const string Source = """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Mvc;

            namespace Sample;

            public interface IOrderService { object? Get(int id); }
            public interface INotifier { }
            public interface IClock { }
            public record CreateOrder(decimal Total);

            public static class ReportHandlers
            {
                public static string Daily(IClock clock) => "report";
            }

            public class Mapper
            {
                public void Map(string from, string to) { }
            }

            public static class Endpoints
            {
                public static void MapEndpoints(WebApplication app)
                {
                    app.MapGet("/health", () => "ok");

                    var orders = app.MapGroup("/api/orders");
                    orders.MapGet("/{id}", (int id, IOrderService service) => service.Get(id));
                    orders.MapPost("/", ([FromBody] CreateOrder order, INotifier notifier) => Results.Ok());

                    app.MapGroup("/api").MapGroup("/reports").MapGet("/daily", ReportHandlers.Daily);

                    new Mapper().Map("a", "b");
                }
            }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        private IReadOnlyList<MinimalApiEndpoint> Analyze()
        {
            return MinimalApiAnalyzer.Analyze(
                _compilation.Tree.GetRoot(),
                _compilation.SemanticModel,
                "Test.cs",
                TestCompilation.IsSourceType,
                CancellationToken.None);
        }

        private MinimalApiEndpoint Endpoint(string method, string route)
        {
            return Assert.Single(Analyze(), e => e.HttpMethod == method && e.Route == route);
        }

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Fact]
        public void Finds_every_route_and_ignores_unrelated_Map_methods()
        {
            var routes = Analyze().Select(e => $"{e.HttpMethod} {e.Route}").OrderBy(r => r).ToList();

            Assert.Equal(
                new[] { "GET /api/orders/{id}", "GET /api/reports/daily", "GET /health", "POST /api/orders" },
                routes);
        }

        [Fact]
        public void Lambda_service_parameters_become_dependencies()
        {
            var endpoint = Endpoint("GET", "/api/orders/{id}");

            Assert.Equal(new[] { "IOrderService" }, endpoint.Dependencies.Select(d => d.Name));
        }

        [Fact]
        public void FromBody_parameters_are_not_dependencies()
        {
            var endpoint = Endpoint("POST", "/api/orders");

            Assert.Equal(new[] { "INotifier" }, endpoint.Dependencies.Select(d => d.Name));
        }

        [Fact]
        public void Method_group_handlers_depend_on_their_class_and_parameters()
        {
            var endpoint = Endpoint("GET", "/api/reports/daily");

            Assert.Equal(
                new[] { "IClock", "ReportHandlers" },
                endpoint.Dependencies.Select(d => d.Name).OrderBy(n => n));
        }

        [Fact]
        public void Records_where_the_route_is_declared()
        {
            var endpoint = Endpoint("GET", "/health");

            Assert.Equal("Endpoints", endpoint.ContainingType?.Name);
            Assert.True(endpoint.Line > 0);
        }
    }
}
