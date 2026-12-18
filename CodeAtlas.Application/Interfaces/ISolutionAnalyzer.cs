using CodeAtlas.Contracts.Models;

namespace CodeAtlas.Application.Interfaces
{
    public interface ISolutionAnalyzer
    {
        Task<CodeGraphDto> AnalyzeAsync(
            string solutionPath,
            CancellationToken cancellationToken
        );
    }
}
