# FreightFlow — Yard & Workshop Management

An internal operations tool for a freight carrier: track trailers through the **yard** (gate check-in, parking, inspections, dispatch) and the **workshop** (maintenance work orders, mechanics, preventive maintenance). The two modules are connected by business rules: a failed inspection automatically opens a work order, and a trailer with open safety-critical work **cannot be dispatched**.

Built with **C# / .NET 10, ASP.NET Core Razor Pages, Entity Framework Core 10, PostgreSQL, xUnit + Testcontainers, Docker, and Azure Pipelines**.

> An independent learning project inspired by yard and workshop management in the trucking industry. It isn't affiliated with, or a copy of, any vendor's software.

![Dashboard](docs/screenshots/dashboard.png)

## The core workflow

| # | What happens | Where the rule lives |
|---|---|---|
| 1 | A trailer arrives at the gate and is **checked in** | `Trailer.CheckIn()` — no duplicate check-ins |
| 2 | It is **parked** at a yard location | `YardService` — one trailer per spot; `YardLocation` — repair bays only take out-of-service trailers |
| 3 | A yard **inspection** finds a damaged tire | `Trailer.RecordInspection()` — failed items need a description |
| 4 | A **Critical work order** is opened automatically | `InspectionService` + `MaintenancePolicy.PriorityForDefect()` |
| 5 | The trailer becomes **out of service** | `WorkOrderIssuer` — High/Critical work blocks dispatch |
| 6 | Dispatch (gate check-out) is **refused** | `Trailer.CheckOut()` |
| 7 | A mechanic is assigned → starts → completes the job | `WorkOrder` state machine + audit history |
| 8 | The trailer is **available again** (once *all* blocking work is closed) | `WorkshopService.ReturnTrailerToServiceIfClearAsync()` |

The same sequence is a unit test: `InspectionToRepairWorkflowTests.TheCompleteDemoScenario_ArriveInspectRepairDispatch`.

| Yard board | Trailer blocked by a work order |
|---|---|
| ![Yard](docs/screenshots/yard-board.png) | ![Trailer](docs/screenshots/trailer-out-of-service.png) |

## Run it locally

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/download) and Docker Desktop.

```bash
# 1. Start PostgreSQL
docker compose up -d db

# 2. Install the EF Core command-line tool (once per machine)
dotnet tool install --global dotnet-ef

# 3. Create the first migration (generates C# that creates the tables) — commit the Migrations folder
dotnet ef migrations add InitialCreate \
  --project src/FreightFlow.Infrastructure \
  --startup-project src/FreightFlow.Web \
  --output-dir Persistence/Migrations

# 4. Run the app (migrations are applied and sample data is seeded on startup)
dotnet run --project src/FreightFlow.Web
```

Open the URL printed in the console (http://localhost:5034). In Development, every SQL statement EF Core runs is logged to the console, which is a good way to learn.

Or run everything in containers: `docker compose up --build` → http://localhost:8080.

> If you run the app *before* step 3, it falls back to `EnsureCreated()` so it still works. In that case, run `docker compose down -v` once to reset the database before you start using migrations.

## Run the tests

```bash
dotnet test                                   # everything
dotnet test tests/FreightFlow.UnitTests       # 63 fast tests, no database needed
dotnet test tests/FreightFlow.IntegrationTests  # real PostgreSQL in Docker (Testcontainers)
```

- **Unit tests** cover the domain rules and application services, using in-memory fakes for the repository interfaces.
- **Integration tests** prove that the EF Core mappings work, that the LINQ queries translate to PostgreSQL, and that database constraints stop race conditions (e.g. two clerks checking in the same trailer at the same moment).

## Solution structure

```
FreightFlow.slnx
├── src/
│   ├── FreightFlow.Domain/          Entities + business rules. No dependencies.
│   ├── FreightFlow.Application/     Use-case services + interfaces (ports). Depends on Domain.
│   ├── FreightFlow.Infrastructure/  EF Core DbContext, mappings, repositories. Implements Application's interfaces.
│   └── FreightFlow.Web/             Razor Pages UI + Program.cs (composition root). Wires everything together.
├── tests/
│   ├── FreightFlow.UnitTests/       xUnit, in-memory fakes
│   └── FreightFlow.IntegrationTests/ xUnit + Testcontainers PostgreSQL
├── database/                        Reference schema + SQL practice queries
├── docs/LEARNING-GUIDE.md           How it all works, and how to reuse the pattern
├── azure-pipelines.yml              CI: build, test, coverage, publish artifact
├── Dockerfile / docker-compose.yml
└── Directory.Build.props / Directory.Packages.props / global.json   Solution-wide settings
```

Dependencies point **inward**: `Web → Application → Domain`, and `Infrastructure → Application`. The business logic has no reference to EF Core, PostgreSQL or ASP.NET.

## Business rules (and how each is enforced)

| Rule | C# (friendly error) | PostgreSQL (safety net) |
|---|---|---|
| A trailer can't be checked in twice | `Trailer.CheckIn` | partial unique index `ux_yard_visits_one_active_per_trailer` |
| One trailer per yard location | `YardService.LoadFreeLocationAsync` | partial unique index `ux_yard_visits_one_trailer_per_location` |
| Trailer numbers / employee numbers are unique | `TrailerService`, `WorkshopService` | unique indexes |
| Out-of-service trailers can't be dispatched | `Trailer.CheckOut` | — |
| Repair bays are only for out-of-service trailers | `YardLocation.EnsureCanAccept` | — |
| Work orders follow Open → Assigned → In progress → Completed (or Cancelled) | `WorkOrder.AllowedTransitions` | — |
| Every status change is audited | `WorkOrderHistoryEntry` | `work_order_history` table |
| Labor hours must be within 0–200 | `WorkOrder.Complete` | `CHECK` constraint |
| Preventive maintenance every 90 days, no duplicate PM orders | `MaintenancePolicy`, `WorkshopService` | — |

## Azure DevOps

`azure-pipelines.yml` runs on every push to `main`: restore → build → unit tests → integration tests → publishes test results and code coverage → publishes the web app as a build artifact. See [docs/LEARNING-GUIDE.md](docs/LEARNING-GUIDE.md#9-azure-devops-boards-and-the-ci-pipeline) for how to set up the project, board and pipeline.

## Learn more

[docs/LEARNING-GUIDE.md](docs/LEARNING-GUIDE.md) explains how .NET solutions are structured, what each framework does, how a request flows through the app, and how to reuse this architecture for other projects.
