using System.Diagnostics;
using System.Text.RegularExpressions;
using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Interfaces;
using CodeAtlas.Application.Options;
using CodeAtlas.Contracts.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;

namespace CodeAtlas.Application.Services
{
    /// <summary>
    /// Thrown when the input is valid but nothing in it could be analysed.
    /// </summary>
    public sealed class SolutionLoadException : Exception
    {
        public SolutionLoadException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Loads a .sln, .slnx or .csproj with Roslyn's MSBuildWorkspace and turns its C# types
    /// into a graph of components (nodes) and relationships (inherits, implements, depends-on).
    /// </summary>
    public class SolutionAnalyzer : ISolutionAnalyzer
    {
        private static readonly string[] SolutionExtensions = { ".sln", ".slnx" };

        private static readonly string[] ProjectExtensions = { ".csproj" };

        private static readonly Regex TargetFrameworkSuffix = new(@"\((net|netstandard|netcoreapp)[^)]*\)$", RegexOptions.Compiled);

        private static readonly Regex TestProjectName = new(@"(\.|^)(Unit|Integration|Functional|Acceptance|E2E)?Tests?$", RegexOptions.Compiled);

        private static readonly string[] TestFrameworkAssemblies = { "xunit.core", "nunit.framework", "Microsoft.VisualStudio.TestPlatform.TestFramework", "TUnit.Core" };

        private readonly AnalysisOptions _options;

        public SolutionAnalyzer()
            : this(new AnalysisOptions())
        {
        }

        public SolutionAnalyzer(AnalysisOptions options)
        {
            _options = options;
        }

        public async Task<CodeGraphDto> AnalyzeAsync(
            string solutionPath,
            CancellationToken cancellationToken)
        {
            var stopwatch = Stopwatch.StartNew();
            var inputPath = ResolveInputPath(solutionPath);
            EnsurePathIsAllowed(inputPath);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(10, _options.TimeoutSeconds)));
            var token = timeout.Token;

            var diagnostics = new List<AnalysisDiagnosticDto>();

            using var workspace = MSBuildWorkspace.Create();

            using var failureRegistration = workspace.RegisterWorkspaceFailedHandler(args =>
            {
                lock (diagnostics)
                {
                    diagnostics.Add(new AnalysisDiagnosticDto(
                        args.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure ? "error" : "warning",
                        args.Diagnostic.Message));
                }
            });

            Solution solution;

            try
            {
                if (ProjectExtensions.Contains(Path.GetExtension(inputPath), StringComparer.OrdinalIgnoreCase))
                {
                    var project = await workspace.OpenProjectAsync(inputPath, cancellationToken: token);
                    solution = project.Solution;
                }
                else
                {
                    solution = await workspace.OpenSolutionAsync(inputPath, cancellationToken: token);
                }
            }
            catch (InvalidOperationException ex)
            {
                // MSBuildWorkspace throws this when a project cannot be opened at all,
                // e.g. "the language 'C#' is not supported".
                throw new SolutionLoadException("The project could not be opened: " + ex.Message);
            }

            var projects = SelectProjects(solution, diagnostics);

            if (projects.Count == 0)
            {
                var reasons = diagnostics.Take(3).Select(d => d.Message);
                throw new SolutionLoadException(
                    "No C# projects could be loaded from the solution. " +
                    "Check that the matching .NET SDK is installed and run 'dotnet restore' first." +
                    (diagnostics.Count > 0 ? " Details: " + string.Join(" | ", reasons) : string.Empty));
            }

            // Pass 1: collect every source type and every minimal API route.
            var types = new Dictionary<string, TypeEntry>(StringComparer.Ordinal);
            var compilations = new List<(Project Project, string Name, Compilation Compilation, List<Document> Documents)>();
            var documentCount = 0;

            foreach (var (project, projectName) in projects)
            {
                token.ThrowIfCancellationRequested();

                var compilation = await project.GetCompilationAsync(token);

                if (compilation is null)
                {
                    diagnostics.Add(new AnalysisDiagnosticDto("warning", "Project could not be compiled and was skipped.", projectName));
                    continue;
                }

                if (compilation.GetSpecialType(SpecialType.System_Object).TypeKind == TypeKind.Error)
                {
                    diagnostics.Add(new AnalysisDiagnosticDto(
                        "warning",
                        "Framework references were not loaded. Restore or build the project first; relationships to external types may be missing.",
                        projectName));
                }

                var documents = project.Documents
                    .Where(d => !_options.ExcludeGeneratedCode || !IsGenerated(d.FilePath))
                    .ToList();

                documentCount += documents.Count;
                compilations.Add((project, projectName, compilation, documents));

                foreach (var document in documents)
                {
                    token.ThrowIfCancellationRequested();

                    var tree = await document.GetSyntaxTreeAsync(token);

                    if (tree is null)
                    {
                        continue;
                    }

                    var semanticModel = compilation.GetSemanticModel(tree);
                    var root = await tree.GetRootAsync(token);

                    foreach (var declaration in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                    {
                        if (semanticModel.GetDeclaredSymbol(declaration, token) is not INamedTypeSymbol symbol)
                        {
                            continue;
                        }

                        var id = GetNodeId(symbol);

                        if (!types.ContainsKey(id))
                        {
                            types[id] = new TypeEntry(
                                symbol.OriginalDefinition,
                                projectName,
                                document.FilePath,
                                declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
                        }
                    }
                }
            }

            if (compilations.Count == 0)
            {
                throw new SolutionLoadException(
                    "The projects were found but none of them could be compiled for analysis." +
                    (diagnostics.Count > 0 ? " Details: " + string.Join(" | ", diagnostics.Take(3).Select(d => d.Message)) : string.Empty));
            }

            bool IsKnownType(INamedTypeSymbol symbol) => types.ContainsKey(GetNodeId(symbol));

            var graphBuilder = new GraphBuilder();

            // Pass 2: nodes with their detected roles.
            foreach (var (id, entry) in types)
            {
                var role = ComponentClassifier.Classify(entry.Symbol);

                graphBuilder.AddNode(new CodeNodeDto(
                    id,
                    entry.Symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    entry.Symbol.ToDisplayString(),
                    GetNodeType(entry.Symbol),
                    entry.ProjectName,
                    SymbolHelpers.NamespaceOf(entry.Symbol),
                    role?.Role,
                    role?.Detail,
                    entry.FilePath,
                    entry.Line));
            }

            // Pass 3: relationships between types.
            foreach (var (id, entry) in types)
            {
                token.ThrowIfCancellationRequested();

                var symbol = entry.Symbol;

                if (symbol.BaseType is { } baseType && IsKnownType(baseType.OriginalDefinition))
                {
                    graphBuilder.AddEdge(id, GetNodeId(baseType), "inherits");
                }

                foreach (var interfaceSymbol in symbol.Interfaces)
                {
                    if (IsKnownType(interfaceSymbol.OriginalDefinition))
                    {
                        graphBuilder.AddEdge(id, GetNodeId(interfaceSymbol), "implements");
                    }
                }

                foreach (var dependency in DependencyAnalyzer.GetDependencies(symbol, IsKnownType))
                {
                    graphBuilder.AddEdge(id, GetNodeId(dependency), "depends-on");
                }
            }

            // Pass 4: minimal API routes become endpoint nodes of their own.
            foreach (var (project, projectName, compilation, documents) in compilations)
            {
                foreach (var document in documents)
                {
                    token.ThrowIfCancellationRequested();

                    var tree = await document.GetSyntaxTreeAsync(token);

                    if (tree is null)
                    {
                        continue;
                    }

                    var root = await tree.GetRootAsync(token);
                    var semanticModel = compilation.GetSemanticModel(tree);

                    foreach (var endpoint in MinimalApiAnalyzer.Analyze(root, semanticModel, document.FilePath ?? string.Empty, IsKnownType, token))
                    {
                        AddMinimalApiEndpoint(graphBuilder, endpoint, projectName);
                    }
                }
            }

            var analyzedProjects = compilations.Count;
            var graphName = Path.GetFileNameWithoutExtension(inputPath);

            var summary = new AnalysisSummaryDto(
                solution.Projects.Select(p => p.FilePath).Distinct().Count(),
                analyzedProjects,
                documentCount,
                graphBuilder.NodeCount,
                graphBuilder.EdgeCount,
                stopwatch.ElapsedMilliseconds);

            return graphBuilder.Build(
                graphName,
                graphName,
                diagnostics.Distinct().ToList(),
                summary);
        }

        private static void AddMinimalApiEndpoint(GraphBuilder graphBuilder, MinimalApiEndpoint endpoint, string projectName)
        {
            var label = $"{endpoint.HttpMethod} {endpoint.Route}";
            var id = $"endpoint:{projectName}:{label}";
            var @namespace = endpoint.ContainingType is null
                ? projectName
                : SymbolHelpers.NamespaceOf(endpoint.ContainingType);

            graphBuilder.AddNode(new CodeNodeDto(
                id,
                label,
                string.IsNullOrEmpty(@namespace) ? label : $"{@namespace}.{label}",
                "endpoint",
                projectName,
                @namespace,
                ComponentRoles.Endpoint,
                "Minimal API",
                endpoint.FilePath,
                endpoint.Line));

            foreach (var dependency in endpoint.Dependencies)
            {
                graphBuilder.AddEdge(id, GetNodeId(dependency), "depends-on");
            }
        }

        /// <summary>
        /// Accepts a solution or project file, or a folder that holds exactly one of them.
        /// </summary>
        internal static string ResolveInputPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Solution path cannot be empty.", nameof(path));
            }

            var fullPath = Path.GetFullPath(path.Trim().Trim('"'));

            if (Directory.Exists(fullPath))
            {
                var solutions = SolutionExtensions
                    .SelectMany(ext => Directory.GetFiles(fullPath, "*" + ext))
                    .ToList();

                if (solutions.Count == 1)
                {
                    return solutions[0];
                }

                if (solutions.Count > 1)
                {
                    throw new ArgumentException(
                        "The folder contains more than one solution. Choose one: " +
                        string.Join(", ", solutions.Select(Path.GetFileName)));
                }

                var projects = Directory.GetFiles(fullPath, "*.csproj");

                if (projects.Length == 1)
                {
                    return projects[0];
                }

                throw new ArgumentException(projects.Length == 0
                    ? "No .sln, .slnx or .csproj file was found in the folder."
                    : "The folder contains several projects and no solution. Choose one: " +
                      string.Join(", ", projects.Select(Path.GetFileName)));
            }

            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException("Solution or project file was not found.", fullPath);
            }

            var extension = Path.GetExtension(fullPath);

            if (!SolutionExtensions.Concat(ProjectExtensions).Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"Unsupported file type '{extension}'. Use a .sln, .slnx or .csproj file. " +
                    "VB.NET and F# projects are not supported.");
            }

            return fullPath;
        }

        private void EnsurePathIsAllowed(string fullPath)
        {
            if (_options.AllowedRoots.Count == 0)
            {
                return;
            }

            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            var allowed = _options.AllowedRoots
                .Select(root => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar)
                .Any(root => fullPath.StartsWith(root, comparison));

            if (!allowed)
            {
                throw new UnauthorizedAccessException(
                    "This path is outside the folders the API is allowed to analyse (Analysis:AllowedRoots).");
            }
        }

        /// <summary>
        /// Keeps one entry per project file (multi-targeted projects load once per target
        /// framework), skips non-C# projects and, if configured, test projects.
        /// </summary>
        private List<(Project Project, string Name)> SelectProjects(Solution solution, List<AnalysisDiagnosticDto> diagnostics)
        {
            var selected = new List<(Project, string)>();

            foreach (var group in solution.Projects.GroupBy(p => p.FilePath ?? p.Name, StringComparer.OrdinalIgnoreCase))
            {
                var project = group.First();
                var name = TargetFrameworkSuffix.Replace(project.Name, string.Empty);

                if (project.Language != LanguageNames.CSharp)
                {
                    diagnostics.Add(new AnalysisDiagnosticDto(
                        "info",
                        $"Skipped: {project.Language} projects are not supported yet.",
                        name));
                    continue;
                }

                if (!_options.IncludeTestProjects && IsTestProject(project, name))
                {
                    continue;
                }

                selected.Add((project, name));
            }

            return selected;
        }

        private static bool IsTestProject(Project project, string name)
        {
            return TestProjectName.IsMatch(name) ||
                   project.MetadataReferences
                       .Select(r => Path.GetFileNameWithoutExtension(r.Display ?? string.Empty))
                       .Any(file => TestFrameworkAssemblies.Contains(file, StringComparer.OrdinalIgnoreCase));
        }

        private static bool IsGenerated(string? filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return false;
            }

            var normalized = filePath.Replace('\\', '/');
            var fileName = Path.GetFileName(normalized);

            return normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase) ||
                   fileName.Equals("Reference.cs", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Ids use the open generic definition so Repository&lt;T&gt; and Repository&lt;User&gt;
        /// map to the same node.
        /// </summary>
        private static string GetNodeId(INamedTypeSymbol symbol)
        {
            return symbol.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        private static string GetNodeType(INamedTypeSymbol symbol)
        {
            return symbol.TypeKind switch
            {
                TypeKind.Interface => "interface",
                TypeKind.Enum => "enum",
                _ when symbol.IsRecord => "record",
                _ => "class",
            };
        }

        private sealed record TypeEntry(
            INamedTypeSymbol Symbol,
            string ProjectName,
            string? FilePath,
            int Line);
    }
}
