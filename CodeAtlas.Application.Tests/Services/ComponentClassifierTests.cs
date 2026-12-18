using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Services;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Services
{
    public class ComponentClassifierTests
    {
        private const string Source = """
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Mvc;
            using Microsoft.Extensions.Hosting;

            namespace Microsoft.EntityFrameworkCore
            {
                public class DbContext { }
            }

            namespace Sample
            {
                public class ShopDbContext : Microsoft.EntityFrameworkCore.DbContext { }

                public class CleanupWorker : BackgroundService
                {
                    protected override Task ExecuteAsync(CancellationToken token) => Task.CompletedTask;
                }

                public interface IRepository<T> { T? Find(int id); }

                public class OrderStore : IRepository<string>
                {
                    public string? Find(int id) => null;
                }

                public class TimingMiddleware(RequestDelegate next)
                {
                    public Task InvokeAsync(HttpContext context) => next(context);
                }

                public class OrdersController : ControllerBase { }

                public record OrderDto(int Id);

                public interface IOrderService { void Place(); }

                public class OrderService : IOrderService
                {
                    public void Place() { }
                }
            }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Theory]
        [InlineData("ShopDbContext", ComponentRoles.Infrastructure, "Database context")]
        [InlineData("CleanupWorker", ComponentRoles.Service, "Background worker")]
        [InlineData("OrderStore", ComponentRoles.Repository, "Repository")]
        [InlineData("TimingMiddleware", ComponentRoles.Infrastructure, "Middleware")]
        [InlineData("OrdersController", ComponentRoles.Endpoint, "API controller")]
        [InlineData("OrderDto", ComponentRoles.Model, "Record")]
        public void Classifies_by_base_types_interfaces_and_shape(string typeName, string expectedRole, string expectedDetail)
        {
            var role = ComponentClassifier.Classify(_compilation.Type(typeName));

            Assert.NotNull(role);
            Assert.Equal(expectedRole, role.Role);
            Assert.Equal(expectedDetail, role.Detail);
        }

        [Theory]
        [InlineData("IOrderService")]
        [InlineData("OrderService")] // left to the UI's naming conventions
        public void Returns_null_when_nothing_is_recognised(string typeName)
        {
            Assert.Null(ComponentClassifier.Classify(_compilation.Type(typeName)));
        }
    }
}
