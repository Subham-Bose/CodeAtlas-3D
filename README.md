# CodeAtlas 3D

Explore the architecture of any C# / .NET solution as an interactive architecture diagram.

CodeAtlas 3D loads a solution with Roslyn, works out what each type does (endpoint, service,
repository, infrastructure, model) and how the types depend on each other, and draws the result
as a diagram: one column per layer (endpoints → services → interfaces → repositories →
infrastructure), a card per component and arrows for the dependencies.

## Screenshots

### Architecture Overview

Explore the architecture of a .NET solution through an interactive dependency graph. Components are grouped by architectural layers, with relationships displayed between them.

<img width="1920" height="1032" alt="image" src="https://github.com/user-attachments/assets/77ba624b-dd23-459a-8291-3ffc70b49c5f" />


### Component Details

Select any component to inspect its category, type, project, namespace, qualified name and other available details.

<img width="1920" height="1032" alt="image" src="https://github.com/user-attachments/assets/1601ff94-9e2f-45e3-bb31-c2103781a670" />


## Features

- **Works with any C# solution.** Open a `.sln`, `.slnx` or `.csproj` file, or a folder that contains one.
- **Finds your entry points**, whatever kind they are:

  | Kind | How it is recognised |
  |---|---|
  | ASP.NET Core / ASP.NET MVC and Web API controllers | `ControllerBase`, `Controller`, `ApiController`, `[ApiController]` |
  | Minimal APIs | `MapGet` / `MapPost` / … calls, including `MapGroup` prefixes; one node per route |
  | Azure Functions (isolated worker and in-process) | `[Function]` / `[FunctionName]`, showing the trigger types (HTTP, Timer, Queue, …) |
  | SignalR hubs, Razor Pages, Blazor components | `Hub`, `PageModel`, `ComponentBase` |
  | gRPC, FastEndpoints, Carter, WCF | Generated gRPC base classes, `Endpoint<…>`, `ICarterModule`, `[ServiceContract]` |

- **Recognises supporting components:** background workers (`BackgroundService`, `IHostedService`),
  repositories, EF `DbContext`s, middleware, filters, MediatR-style handlers and message consumers.
- **Maps the dependencies between them:**
  - constructor injection, including primary constructors
  - `[FromServices]` parameters and `[Inject]` properties
  - wrapped dependencies such as `IEnumerable<IFoo>`, `Lazy<IFoo>`, `Func<IFoo>` and `IFoo[]`
  - inheritance and interface implementation
- **Keeps the view to the architecture.** DTOs, records, enums, options and exceptions are left out
  so the graph shows the parts of the system rather than every type.
- **Built for large solutions.** Pan and zoom, click a card to focus on it and its direct
  connections, search for a class by name, and filter to a single project.
- **Tells you when the graph may be incomplete.** Load problems (missing SDK, packages not restored,
  unsupported project types) appear as warnings next to the graph.

## How it works

```
Angular UI (SVG)       ──POST /api/analysis/solution──▶  ASP.NET Core API
                                                          │
                                                          ▼
                                     Roslyn MSBuildWorkspace opens the solution
                                     → collects C# types and minimal API routes
                                     → classifies each type (ComponentClassifier)
                                     → builds nodes + edges (GraphBuilder)
```

| Project | Purpose |
|---|---|
| `CodeAtlas.Api` | ASP.NET Core Web API: `POST /api/analysis/solution` |
| `CodeAtlas.Application` | Roslyn analysis: `SolutionAnalyzer`, the role analyzers and `GraphBuilder` |
| `CodeAtlas.Contracts` | Request/response DTOs shared by the API |
| `CodeAtlas.Application.Tests` | xUnit tests for the analyzers, plus end-to-end tests that load a real solution |
| `codeatlas-learning` | Angular 21 front end with the architecture diagram (`features/code-graph`) |

## Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download). Install every SDK version the solutions you
  analyse need. MSBuild runs on the machine that hosts the API.
- Node.js 20+ and npm (for the Angular UI).
- **Restore or build the solution you want to analyse first** (`dotnet restore`). Without its packages
  some relationships to external types can't be resolved.

## Getting started

```bash
# 1. API
cd CodeAtlas.Api
dotnet run --launch-profile https        # https://localhost:7200

# 2. UI (in a second terminal)
cd codeatlas-learning
npm install
npm start                                 # http://localhost:4200
```

Open http://localhost:4200 and enter a path such as `C:/Projects/MyApp/MyApp.sln`.

## Running the tests

```bash
dotnet test CodeAtlas.Application.Tests

# Skip the slower end-to-end tests that run MSBuild:
dotnet test CodeAtlas.Application.Tests --filter "Category!=Integration"
```

The analyzer tests compile small C# snippets in memory, so they need no sample projects. The
integration tests write a small solution to a temp folder and analyse it, so they need the
.NET 10 SDK.

Front end (Vitest, run from `codeatlas-learning`):

```bash
npm test                 # watch mode
npm run test:coverage    # single run with a coverage report; fails below the thresholds in angular.json
```

The diagram layout (`graph-layout.ts`) is plain TypeScript and is tested on its own.

## Configuration

`CodeAtlas.Api/appsettings.json`:

| Setting | Default | Meaning |
|---|---|---|
| `Cors:AllowedOrigins` | `["http://localhost:4200"]` | Origins allowed to call the API |
| `Analysis:AllowedRoots` | `[]` (any path) | Folders the API may read. **Set this if anyone else can reach the API** |
| `Analysis:TimeoutSeconds` | `300` | Maximum time for one analysis |
| `Analysis:ExcludeGeneratedCode` | `true` | Skip `obj/`, `*.g.cs`, `*.designer.cs` |
| `Analysis:IncludeTestProjects` | `true` | Analyse test projects (the UI hides them by default) |

The UI reads the API address from `codeatlas-learning/src/app/core/config/api.config.ts`.

## API

```http
POST /api/analysis/solution
Content-Type: application/json

{ "solutionPath": "C:/Projects/MyApp/MyApp.sln" }
```

The response is a graph: `nodes` (with `role` and `roleDetail`), `edges` (`inherits`, `implements`,
`depends-on`), `diagnostics` and a `summary`. Errors return `{ "message": "…" }` with status
400, 403, 404, 408 or 422.

## Limitations

- **C# only.** VB.NET and F# projects are skipped, and you're told which ones.
- **Not followed yet:** method calls, service-locator calls (`GetService<T>()`) and dependencies
  registered by factory lambdas.
- **The solution must be on the API's own machine.** The path is read there, so the API is meant
  to run locally next to your code. It isn't built to be hosted publicly.
- **Large solutions can take a minute or more** to load, because MSBuild evaluates every project.

## Roadmap

- [ ] Method-call ("calls") edges
- [ ] Upload a zipped solution or clone a Git URL instead of a local path
- [ ] Export the graph (PNG / JSON)

## Contributing

Issues and pull requests are welcome. Please open an issue first for larger changes.

## License

[MIT](LICENSE) © _Your name_
