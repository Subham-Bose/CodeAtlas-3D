namespace CodeAtlas.Contracts.Models;

/// <summary>
/// A type (or a synthetic element such as a minimal API route) in the analysed code base.
/// </summary>
/// <param name="Role">
/// Architectural role detected by the analyzers: endpoint, service, repository,
/// infrastructure, model or null when nothing could be recognised.
/// </param>
/// <param name="RoleDetail">
/// Human readable detail for the role, e.g. "API controller", "Azure Function",
/// "Minimal API (GET /users)" or "Background worker".
/// </param>
public sealed record CodeNodeDto(
    string Id,
    string Name,
    string QualifiedName,
    string Type,
    string? ProjectName = null,
    string? Namespace = null,
    string? Role = null,
    string? RoleDetail = null,
    string? FilePath = null,
    int? Line = null
);

public sealed record CodeEdgeDto(
    string Id,
    string SourceId,
    string TargetId,
    string Type
);

/// <summary>
/// A problem found while loading or analysing the solution. The analysis still returns
/// a graph, but it may be incomplete when warnings are present.
/// </summary>
/// <param name="Severity">"error", "warning" or "info".</param>
public sealed record AnalysisDiagnosticDto(
    string Severity,
    string Message,
    string? Project = null
);

public sealed record AnalysisSummaryDto(
    int ProjectCount,
    int AnalyzedProjectCount,
    int DocumentCount,
    int NodeCount,
    int EdgeCount,
    long DurationMs
);

public sealed record CodeGraphDto(
    string Id,
    string Name,
    IReadOnlyList<CodeNodeDto> Nodes,
    IReadOnlyList<CodeEdgeDto> Edges,
    IReadOnlyList<AnalysisDiagnosticDto>? Diagnostics = null,
    AnalysisSummaryDto? Summary = null
);
