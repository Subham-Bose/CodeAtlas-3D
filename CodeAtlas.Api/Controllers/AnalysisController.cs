using CodeAtlas.Application.Interfaces;
using CodeAtlas.Application.Services;
using CodeAtlas.Contracts.Models;
using Microsoft.AspNetCore.Mvc;

namespace CodeAtlas.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AnalysisController : ControllerBase
    {
        private readonly ISolutionAnalyzer _analyzer;

        private readonly ILogger<AnalysisController> _logger;

        public AnalysisController(
            ISolutionAnalyzer analyzer,
            ILogger<AnalysisController> logger)
        {
            _analyzer = analyzer;
            _logger = logger;
        }

        /// <summary>
        /// Analyses a .sln, .slnx or .csproj file (or a folder holding one) on this machine.
        /// </summary>
        [HttpPost("solution")]
        public async Task<IActionResult> AnalyzeSolution(
            [FromBody] AnalyzeSolutionRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                var graph = await _analyzer.AnalyzeAsync(
                    request.SolutionPath,
                    cancellationToken);

                return Ok(graph);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (FileNotFoundException ex)
            {
                return NotFound(new { message = $"{ex.Message} ({ex.FileName})" });
            }
            catch (DirectoryNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
            }
            catch (SolutionLoadException ex)
            {
                return UnprocessableEntity(new { message = ex.Message });
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return StatusCode(
                    StatusCodes.Status408RequestTimeout,
                    new { message = "The analysis took too long and was cancelled. Increase Analysis:TimeoutSeconds for large solutions." });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Analysis of {Path} failed", request.SolutionPath);

                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new { message = "The solution could not be analysed: " + ex.Message });
            }
        }
    }
}
