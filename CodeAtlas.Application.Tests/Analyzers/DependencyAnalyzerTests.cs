using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Analyzers
{
    public class DependencyAnalyzerTests
    {
        private const string Source = """
            using Microsoft.AspNetCore.Mvc;
            using Microsoft.Extensions.Logging;

            namespace Sample;

            public interface IOrderStore { }
            public interface IPriceRule { }
            public interface INotifier { }
            public interface IClock { }
            public interface IAuditLog { }
            public interface IRepository<T> { }
            public class Order { }

            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class InjectAttribute : System.Attribute { }

            public class OrderService(
                IOrderStore store,
                IEnumerable<IPriceRule> rules,
                Lazy<INotifier> notifier,
                Func<IClock> clock,
                IAuditLog[] logs,
                ILogger<OrderService> logger,
                string name)
            {
            }

            public class Reporter(ILogger<OrderService> logger, IClock clock) { }

            public class GenericConsumer
            {
                public GenericConsumer(IRepository<Order> orders) { }
            }

            public class OrdersController : ControllerBase
            {
                public IActionResult Get([FromServices] INotifier notifier, int id) => Ok();
            }

            public class OrderPage
            {
                [Inject]
                public IClock Clock { get; set; } = default!;
            }

            public class NoDependencies { }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        private IReadOnlyList<string> DependenciesOf(string typeName)
        {
            return DependencyAnalyzer
                .GetDependencies(_compilation.Type(typeName), TestCompilation.IsSourceType)
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();
        }

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Fact]
        public void Unwraps_collections_lazy_func_and_arrays_and_ignores_external_types()
        {
            Assert.Equal(
                new[] { "IAuditLog", "IClock", "INotifier", "IOrderStore", "IPriceRule" },
                DependenciesOf("OrderService"));
        }

        [Fact]
        public void Logger_category_types_are_not_dependencies()
        {
            Assert.Equal(new[] { "IClock" }, DependenciesOf("Reporter"));
        }

        [Fact]
        public void Generic_dependencies_point_at_the_open_definition()
        {
            var dependency = Assert.Single(
                DependencyAnalyzer.GetDependencies(_compilation.Type("GenericConsumer"), TestCompilation.IsSourceType));

            Assert.Equal("IRepository", dependency.Name);
            Assert.True(dependency.IsDefinition);
        }

        [Fact]
        public void Includes_FromServices_action_parameters()
        {
            Assert.Equal(new[] { "INotifier" }, DependenciesOf("OrdersController"));
        }

        [Fact]
        public void Includes_Inject_properties()
        {
            Assert.Equal(new[] { "IClock" }, DependenciesOf("OrderPage"));
        }

        [Fact]
        public void Returns_nothing_for_types_without_dependencies()
        {
            Assert.Empty(DependenciesOf("NoDependencies"));
        }
    }
}
