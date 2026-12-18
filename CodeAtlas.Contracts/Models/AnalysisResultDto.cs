namespace CodeAtlas.Contracts.Models
{
    public sealed record AnalysisResultDto(
        string SolutionName,
        int ProjectCount,
        int NodeCount,
        int EdgeCount,
        CodeGraphDto Graph
    );
}
