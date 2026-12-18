using CodeAtlas.Application.Options;
using CodeAtlas.Application.Services;

namespace CodeAtlas.Application.Tests.Services
{
    public sealed class SolutionPathTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("codeatlas-path-").FullName;

        public void Dispose()
        {
            Directory.Delete(_folder, recursive: true);
        }

        private string CreateFile(string name)
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, string.Empty);
            return path;
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Rejects_an_empty_path(string path)
        {
            Assert.Throws<ArgumentException>(() => SolutionAnalyzer.ResolveInputPath(path));
        }

        [Fact]
        public void Reports_a_missing_file()
        {
            Assert.Throws<FileNotFoundException>(() =>
                SolutionAnalyzer.ResolveInputPath(Path.Combine(_folder, "Missing.sln")));
        }

        [Theory]
        [InlineData("App.vbproj")]
        [InlineData("notes.txt")]
        public void Rejects_unsupported_file_types(string fileName)
        {
            var path = CreateFile(fileName);

            Assert.Throws<ArgumentException>(() => SolutionAnalyzer.ResolveInputPath(path));
        }

        [Theory]
        [InlineData("App.sln")]
        [InlineData("App.slnx")]
        [InlineData("App.csproj")]
        public void Accepts_solution_and_project_files(string fileName)
        {
            var path = CreateFile(fileName);

            Assert.Equal(path, SolutionAnalyzer.ResolveInputPath(path));
        }

        [Fact]
        public void Strips_surrounding_quotes()
        {
            var path = CreateFile("App.sln");

            Assert.Equal(path, SolutionAnalyzer.ResolveInputPath($"\"{path}\""));
        }

        [Fact]
        public void A_folder_with_one_solution_resolves_to_it()
        {
            var solution = CreateFile("App.slnx");
            CreateFile("App.csproj");

            Assert.Equal(solution, SolutionAnalyzer.ResolveInputPath(_folder));
        }

        [Fact]
        public void A_folder_with_only_one_project_resolves_to_it()
        {
            var project = CreateFile("App.csproj");

            Assert.Equal(project, SolutionAnalyzer.ResolveInputPath(_folder));
        }

        [Fact]
        public void A_folder_with_several_solutions_is_ambiguous()
        {
            CreateFile("App.sln");
            CreateFile("App.slnx");

            var error = Assert.Throws<ArgumentException>(() => SolutionAnalyzer.ResolveInputPath(_folder));
            Assert.Contains("more than one solution", error.Message);
        }

        [Fact]
        public void An_empty_folder_is_rejected()
        {
            Assert.Throws<ArgumentException>(() => SolutionAnalyzer.ResolveInputPath(_folder));
        }

        [Fact]
        public async Task Paths_outside_the_allowed_roots_are_refused()
        {
            var path = CreateFile("App.sln");
            var analyzer = new SolutionAnalyzer(new AnalysisOptions
            {
                AllowedRoots = { Path.Combine(_folder, "allowed") },
            });

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                analyzer.AnalyzeAsync(path, CancellationToken.None));
        }
    }
}
