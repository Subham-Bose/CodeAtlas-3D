using CodeAtlas.Application.Services;
using CodeAtlas.Contracts.Models;

namespace CodeAtlas.Application.Tests.Services
{
    public class GraphBuilderTests
    {
        [Fact]
        public void Keeps_the_first_node_for_a_repeated_id()
        {
            var builder = new GraphBuilder();

            builder.AddNode("a", "First", "A.First", "class");
            builder.AddNode("a", "Second", "A.Second", "class");

            var node = Assert.Single(builder.Build("g", "g").Nodes);
            Assert.Equal("First", node.Name);
        }

        [Fact]
        public void Adds_an_edge_only_when_both_ends_exist()
        {
            var builder = new GraphBuilder();
            builder.AddNode("a", "A", "A", "class");
            builder.AddNode("b", "B", "B", "class");

            builder.AddEdge("a", "b", "depends-on");
            builder.AddEdge("a", "missing", "depends-on");

            var edge = Assert.Single(builder.Build("g", "g").Edges);
            Assert.Equal("a|depends-on|b", edge.Id);
        }

        [Fact]
        public void Ignores_self_references_and_duplicate_edges()
        {
            var builder = new GraphBuilder();
            builder.AddNode("a", "A", "A", "class");
            builder.AddNode("b", "B", "B", "class");

            builder.AddEdge("a", "a", "depends-on");
            builder.AddEdge("a", "b", "implements");
            builder.AddEdge("a", "b", "implements");

            Assert.Single(builder.Build("g", "g").Edges);
            Assert.Equal(1, builder.EdgeCount);
        }

        [Fact]
        public void Build_carries_diagnostics_and_summary()
        {
            var builder = new GraphBuilder();
            var diagnostics = new[] { new AnalysisDiagnosticDto("warning", "Not restored", "Web") };
            var summary = new AnalysisSummaryDto(2, 1, 3, 0, 0, 10);

            var graph = builder.Build("id", "Name", diagnostics, summary);

            Assert.Equal("Name", graph.Name);
            Assert.Same(diagnostics, graph.Diagnostics);
            Assert.Same(summary, graph.Summary);
        }
    }
}
