using CodeAtlas.Application.Interfaces;
using CodeAtlas.Application.Options;
using CodeAtlas.Application.Services;
using Microsoft.Build.Locator;

// Must run before any MSBuild type is loaded. Picks the newest .NET SDK on this machine;
// that SDK has to be able to build the solutions you analyse.
if (!MSBuildLocator.IsRegistered)
{
    MSBuildLocator.RegisterDefaults();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

var analysisOptions = builder.Configuration
    .GetSection(AnalysisOptions.SectionName)
    .Get<AnalysisOptions>() ?? new AnalysisOptions();

builder.Services.AddSingleton(analysisOptions);

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? new[] { "http://localhost:4200" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularApp", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddScoped<ISolutionAnalyzer, SolutionAnalyzer>();

var app = builder.Build();

app.UseCors("AngularApp");

app.MapControllers();

app.Run();
