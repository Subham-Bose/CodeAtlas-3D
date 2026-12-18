namespace CodeAtlas.Contracts.Models
{
    /// <param name="SolutionPath">
    /// Path to a .sln, .slnx or .csproj file, or to a folder that contains exactly one
    /// solution file. The path is read on the machine that runs the API.
    /// </param>
    public sealed record AnalyzeSolutionRequest(
        string SolutionPath
    );
}
