namespace CodeAtlas.Application.Options
{
    /// <summary>
    /// Settings for solution analysis, bound from the "Analysis" section of appsettings.json.
    /// </summary>
    public sealed class AnalysisOptions
    {
        public const string SectionName = "Analysis";

        /// <summary>
        /// Folders the API is allowed to analyse. Empty means any path on the machine.
        /// Set this whenever the API is reachable by anyone other than you.
        /// </summary>
        public List<string> AllowedRoots { get; set; } = new();

        /// <summary>
        /// Maximum time for one analysis before it is cancelled.
        /// </summary>
        public int TimeoutSeconds { get; set; } = 300;

        /// <summary>
        /// Skip generated files (obj/, *.g.cs, *.designer.cs, *.generated.cs).
        /// </summary>
        public bool ExcludeGeneratedCode { get; set; } = true;

        /// <summary>
        /// Analyse test projects as well. The UI hides them by default either way.
        /// </summary>
        public bool IncludeTestProjects { get; set; } = true;
    }
}
