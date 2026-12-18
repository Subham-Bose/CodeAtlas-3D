using System.Diagnostics;
using CodeAtlas.Application.Services;
using CodeAtlas.Contracts.Models;

namespace CodeAtlas.Application.Tests.Services
{
    /// <summary>
    /// Writes a small solution to a temp folder and analyses it end to end with MSBuild.
    /// Needs the .NET SDK on the machine running the tests (as the API itself does).
    /// </summary>
    [Trait("Category", "Integration")]
    public sealed class SolutionAnalyzerIntegrationTests : IAsyncLifetime
    {
        private const string LibraryProject = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """;

        private const string LibrarySource = """
            namespace Shop.Core;

            public interface IRepository<T> { T? Find(int id); }

            public class Repository<T> : IRepository<T>
            {
                public T? Find(int id) => default;
            }

            public record Order(int Id);

            public interface IOrderService { Order? Get(int id); }

            public interface IPriceRule { }

            public class DiscountRule : IPriceRule { }

            public class OrderService(IRepository<Order> orders, IEnumerable<IPriceRule> rules) : IOrderService
            {
                public Order? Get(int id) => orders.Find(id);
            }

            public class BackgroundCleanup(IOrderService orders) : Microsoft.Extensions.Hosting.IHostedService
            {
                public Task StartAsync(CancellationToken token) => Task.CompletedTask;
                public Task StopAsync(CancellationToken token) => Task.CompletedTask;
            }
            """;

        // IHostedService is declared locally so the test project needs no packages restored.
        private const string HostingStub = """
            namespace Microsoft.Extensions.Hosting;

            public interface IHostedService
            {
                Task StartAsync(CancellationToken token);
                Task StopAsync(CancellationToken token);
            }
            """;

        private readonly string _folder = Directory.CreateTempSubdirectory("codeatlas-solution-").FullName;

        private string SolutionPath => Path.Combine(_folder, "Shop.slnx");

        public async Task InitializeAsync()
        {
            var projectFolder = Directory.CreateDirectory(Path.Combine(_folder, "Shop.Core")).FullName;

            await File.WriteAllTextAsync(Path.Combine(projectFolder, "Shop.Core.csproj"), LibraryProject);
            await File.WriteAllTextAsync(Path.Combine(projectFolder, "Shop.cs"), LibrarySource);
            await File.WriteAllTextAsync(Path.Combine(projectFolder, "Hosting.cs"), HostingStub);
            await File.WriteAllTextAsync(
                SolutionPath,
                "<Solution>\n  <Project Path=\"Shop.Core/Shop.Core.csproj\" />\n</Solution>\n");

            await RestoreAsync(SolutionPath);
        }

        public Task DisposeAsync()
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (IOException)
            {
                // The MSBuild build host can still hold files for a moment; the OS cleans temp.
            }

            return Task.CompletedTask;
        }

        [Fact]
        public async Task Analyses_a_solution_from_disk()
        {
            var graph = await new SolutionAnalyzer().AnalyzeAsync(SolutionPath, CancellationToken.None);

            Assert.Equal("Shop", graph.Name);
            Assert.NotNull(graph.Summary);
            Assert.Equal(1, graph.Summary.AnalyzedProjectCount);
            Assert.DoesNotContain(graph.Diagnostics ?? [], d => d.Severity == "error");

            var service = Node(graph, "OrderService");
            Assert.Equal("Shop.Core", service.ProjectName);
            Assert.Equal("Shop.Core", service.Namespace);

            Assert.Equal("service", Node(graph, "BackgroundCleanup").Role);
            Assert.Equal("model", Node(graph, "Order").Role);
        }

        [Fact]
        public async Task Builds_relationships_with_generic_types_collapsed_to_one_node()
        {
            var graph = await new SolutionAnalyzer().AnalyzeAsync(SolutionPath, CancellationToken.None);

            Assert.Single(graph.Nodes, n => n.Name == "IRepository<T>");

            var edges = graph.Edges
                .Select(e => $"{Name(graph, e.SourceId)} -{e.Type}-> {Name(graph, e.TargetId)}")
                .ToHashSet();

            Assert.Contains("OrderService -depends-on-> IRepository<T>", edges);
            Assert.Contains("OrderService -depends-on-> IPriceRule", edges);
            Assert.Contains("OrderService -implements-> IOrderService", edges);
            Assert.Contains("Repository<T> -implements-> IRepository<T>", edges);
            Assert.Contains("BackgroundCleanup -depends-on-> IOrderService", edges);
        }

        [Fact]
        public async Task Accepts_the_project_file_directly()
        {
            var projectPath = Path.Combine(_folder, "Shop.Core", "Shop.Core.csproj");

            var graph = await new SolutionAnalyzer().AnalyzeAsync(projectPath, CancellationToken.None);

            Assert.Contains(graph.Nodes, n => n.Name == "OrderService");
        }

        private static CodeNodeDto Node(CodeGraphDto graph, string name)
        {
            return Assert.Single(graph.Nodes, n => n.Name == name);
        }

        private static string Name(CodeGraphDto graph, string id)
        {
            return graph.Nodes.Single(n => n.Id == id).Name;
        }

        private static async Task RestoreAsync(string path)
        {
            using var process = Process.Start(new ProcessStartInfo("dotnet", $"restore \"{path}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;

            await process.WaitForExitAsync();
        }
    }
}
