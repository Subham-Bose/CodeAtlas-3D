using CodeAtlas.Contracts.Models;

namespace CodeAtlas.Application.Services
{
    public sealed class GraphBuilder
    {
        private readonly Dictionary<string, CodeNodeDto> _nodes = new();

        private readonly Dictionary<string, CodeEdgeDto> _edges = new();

        public int NodeCount => _nodes.Count;

        public int EdgeCount => _edges.Count;

        public bool ContainsNode(string id) => _nodes.ContainsKey(id);

        public void AddNode(CodeNodeDto node)
        {
            _nodes.TryAdd(node.Id, node);
        }

        public void AddNode(
            string id,
            string name,
            string qualifiedName,
            string type,
            string? projectName = null,
            string? @namespace = null)
        {
            AddNode(new CodeNodeDto(
                id,
                name,
                qualifiedName,
                type,
                projectName,
                @namespace));
        }

        public void AddEdge(
            string sourceId,
            string targetId,
            string type)
        {
            if (sourceId == targetId ||
                !_nodes.ContainsKey(sourceId) ||
                !_nodes.ContainsKey(targetId))
            {
                return;
            }

            var edgeId = $"{sourceId}|{type}|{targetId}";

            _edges.TryAdd(edgeId, new CodeEdgeDto(
                edgeId,
                sourceId,
                targetId,
                type));
        }

        public CodeGraphDto Build(
            string graphId,
            string graphName,
            IReadOnlyList<AnalysisDiagnosticDto>? diagnostics = null,
            AnalysisSummaryDto? summary = null)
        {
            return new CodeGraphDto(
                graphId,
                graphName,
                _nodes.Values.ToList(),
                _edges.Values.ToList(),
                diagnostics,
                summary);
        }
    }
}
