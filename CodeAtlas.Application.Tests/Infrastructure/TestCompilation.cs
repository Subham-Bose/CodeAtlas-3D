using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CodeAtlas.Application.Tests.Infrastructure
{
    /// <summary>
    /// Compiles C# source in memory against the .NET and ASP.NET Core assemblies the test
    /// host is running on, so analyzers can be tested without MSBuild or files on disk.
    /// </summary>
    internal sealed class TestCompilation
    {
        private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(LoadReferences);

        // Same as <ImplicitUsings>enable</ImplicitUsings> in a project.
        private const string GlobalUsings = """
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Threading;
            global using System.Threading.Tasks;
            """;

        private TestCompilation(CSharpCompilation compilation, SyntaxTree tree)
        {
            Compilation = compilation;
            Tree = tree;
            SemanticModel = compilation.GetSemanticModel(tree);
        }

        public CSharpCompilation Compilation { get; }

        public SyntaxTree Tree { get; }

        public SemanticModel SemanticModel { get; }

        public static TestCompilation Create(string source)
        {
            var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);

            var tree = CSharpSyntaxTree.ParseText(source, parseOptions, path: "Test.cs");

            var usings = CSharpSyntaxTree.ParseText(GlobalUsings, parseOptions, path: "GlobalUsings.cs");

            var compilation = CSharpCompilation.Create(
                "TestAssembly",
                new[] { tree, usings },
                References.Value,
                new CSharpCompilationOptions(
                    OutputKind.DynamicallyLinkedLibrary,
                    nullableContextOptions: NullableContextOptions.Enable));

            return new TestCompilation(compilation, tree);
        }

        /// <summary>
        /// The single type in the source with this name (simple name, no namespace).
        /// </summary>
        public INamedTypeSymbol Type(string name)
        {
            var matches = Compilation
                .GetSymbolsWithName(name, SymbolFilter.Type)
                .OfType<INamedTypeSymbol>()
                .ToList();

            Assert.True(matches.Count == 1, $"Expected exactly one type named '{name}', found {matches.Count}.");
            return matches[0];
        }

        /// <summary>
        /// True for types declared in the test source, mirroring how SolutionAnalyzer treats
        /// types that belong to the analysed solution.
        /// </summary>
        public static bool IsSourceType(INamedTypeSymbol symbol)
        {
            return symbol.OriginalDefinition.Locations.Any(location => location.IsInSource);
        }

        /// <summary>
        /// Compilation errors, for asserting the test source itself is valid.
        /// </summary>
        public IReadOnlyList<string> Errors()
        {
            return Compilation
                .GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d => d.ToString())
                .ToList();
        }

        private static IReadOnlyList<MetadataReference> LoadReferences()
        {
            var trusted = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

            return trusted
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return name.StartsWith("System.", StringComparison.Ordinal) ||
                           name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) ||
                           name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) ||
                           name is "netstandard.dll" or "mscorlib.dll";
                })
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                .ToList();
        }
    }
}
