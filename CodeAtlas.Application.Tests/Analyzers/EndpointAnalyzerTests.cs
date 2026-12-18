using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Analyzers
{
    public class EndpointAnalyzerTests
    {
        // Azure Functions attributes are declared here so the tests need no Functions packages;
        // the analyzer matches attributes by name.
        private const string Source = """
            using Microsoft.AspNetCore.Mvc.RazorPages;
            using Microsoft.AspNetCore.SignalR;

            namespace Microsoft.Azure.Functions.Worker
            {
                public sealed class FunctionAttribute(string name) : System.Attribute { }
                public sealed class HttpTriggerAttribute(params string[] methods) : System.Attribute { }
                public sealed class TimerTriggerAttribute(string schedule) : System.Attribute { }
            }

            namespace Microsoft.Azure.WebJobs
            {
                public sealed class FunctionNameAttribute(string name) : System.Attribute { }
                public sealed class QueueTriggerAttribute(string queue) : System.Attribute { }
            }

            namespace Sample
            {
                using Microsoft.Azure.Functions.Worker;
                using Microsoft.Azure.WebJobs;

                public class OrderFunctions
                {
                    [Function("GetOrder")]
                    public object Get([HttpTrigger("get")] object request) => request;

                    [Function("Nightly")]
                    public void Nightly([TimerTrigger("0 0 * * *")] object timer) { }
                }

                public static class QueueFunction
                {
                    [FunctionName("Queue")]
                    public static void Run([QueueTrigger("orders")] string message) { }
                }

                public class ChatHub : Hub { }

                public class IndexModel : PageModel { }

                public class OrderService
                {
                    public void Run() { }
                }
            }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Fact]
        public void Isolated_worker_functions_list_their_triggers()
        {
            var role = EndpointAnalyzer.TryClassify(_compilation.Type("OrderFunctions"));

            Assert.NotNull(role);
            Assert.Equal(ComponentRoles.Endpoint, role.Role);
            Assert.Equal("Azure Functions ×2 (HTTP, Timer)", role.Detail);
        }

        [Fact]
        public void In_process_static_functions_are_recognised()
        {
            var role = EndpointAnalyzer.TryClassify(_compilation.Type("QueueFunction"));

            Assert.NotNull(role);
            Assert.Equal("Azure Function (Queue)", role.Detail);
        }

        [Theory]
        [InlineData("ChatHub", "SignalR hub")]
        [InlineData("IndexModel", "Razor Page")]
        public void Recognises_hubs_and_pages(string typeName, string expectedDetail)
        {
            var role = EndpointAnalyzer.TryClassify(_compilation.Type(typeName));

            Assert.NotNull(role);
            Assert.Equal(expectedDetail, role.Detail);
        }

        [Fact]
        public void Ignores_ordinary_classes()
        {
            Assert.Null(EndpointAnalyzer.TryClassify(_compilation.Type("OrderService")));
        }
    }
}
