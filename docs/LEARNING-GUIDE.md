# FreightFlow Learning Guide

This guide explains how this .NET project is put together and why, so you can explain it in an interview and reuse the same structure for any other .NET application.

**Contents**

1. [How a .NET solution is organized](#1-how-a-net-solution-is-organized)
2. [The four layers and why they exist](#2-the-four-layers-and-why-they-exist)
3. [The frameworks in play, and what each one does](#3-the-frameworks-in-play-and-what-each-one-does)
4. [Following one click through the whole system](#4-following-one-click-through-the-whole-system)
5. [Dependency injection](#5-dependency-injection-the-glue)
6. [Entity Framework Core and the database](#6-entity-framework-core-and-the-database)
7. [C# and OOP: how the domain is modelled](#7-c-and-oop-how-the-domain-is-modelled)
8. [Testing strategy](#8-testing-strategy)
9. [Azure DevOps: boards and the CI pipeline](#9-azure-devops-boards-and-the-ci-pipeline)
10. [Generalizing: using this blueprint for any .NET app](#10-generalizing-using-this-blueprint-for-any-net-app)
11. [Interview talking points](#11-interview-talking-points)
12. [Make it yours: rebuild order and extension exercises](#12-make-it-yours-rebuild-order-and-extension-exercises)

---

## 1. How a .NET solution is organized

| Term | What it is | In this repo |
|---|---|---|
| **SDK** | The `dotnet` command-line toolchain: compiler, build system (MSBuild), NuGet client, test runner. | Pinned to .NET 10 in `global.json` |
| **Solution** (`.sln` / `.slnx`) | A list of projects that belong together. It is only a container; it doesn't compile anything itself. `.slnx` is the newer XML format (.NET 9+). | `FreightFlow.slnx` |
| **Project** (`.csproj`) | One unit of compilation. It produces one **assembly** (a `.dll`, or an executable). It declares its target framework, package references and project references. | 6 projects |
| **Assembly** | The compiled output. Code in one assembly can only see `public` types of another, or `internal` ones if `InternalsVisibleTo` allows it. | `FreightFlow.Domain.dll`, ... |
| **NuGet package** | A downloadable library (like npm or Maven). | EF Core, Npgsql, xUnit |
| **Target framework** | Which .NET version the code compiles against. | `net10.0` |
| **Namespace** | A logical grouping of types. By convention it mirrors the folder path. | `FreightFlow.Application.Yard` |

**Solution-wide files** sit in the root folder; MSBuild finds them automatically:

- `Directory.Build.props` is imported into every project. It holds shared settings (`net10.0`, nullable reference types, implicit usings), so each `.csproj` stays tiny.
- `Directory.Packages.props` is **Central Package Management**. Every NuGet version is declared once, and projects say `<PackageReference Include="Npgsql..." />` without a version, so the solution can't drift onto mismatched versions. Interviewers like this one.
- `global.json` pins the SDK version so every developer and the CI agent build with the same toolchain.
- `.editorconfig` holds shared code-style rules that the IDE enforces.

Useful CLI commands you should know by heart:

```bash
dotnet new sln -n MyApp                    # create a solution
dotnet new classlib -o src/MyApp.Domain    # create a class library
dotnet new webapp -o src/MyApp.Web         # Razor Pages app   (webapi = Web API, blazor = Blazor)
dotnet new xunit -o tests/MyApp.UnitTests  # xUnit test project
dotnet sln add src/MyApp.Domain            # add a project to the solution
dotnet add src/MyApp.Web reference src/MyApp.Domain   # project reference
dotnet add src/MyApp.Infrastructure package Npgsql.EntityFrameworkCore.PostgreSQL
dotnet build | dotnet test | dotnet run --project src/MyApp.Web | dotnet publish -c Release
```

---

## 2. The four layers and why they exist

```
                ┌───────────────────────────┐
                │   FreightFlow.Web         │  Razor Pages, Program.cs
                │   (presentation +         │  — knows about every project,
                │    composition root)      │    wires them together with DI
                └──────┬──────────────┬─────┘
                       │              │
                       ▼              ▼
┌───────────────────────────┐   ┌───────────────────────────┐
│ FreightFlow.Application   │◄──│ FreightFlow.Infrastructure│
│ use cases (services),     │   │ EF Core, PostgreSQL,      │
│ interfaces it NEEDS       │   │ repositories that         │
│ (ITrailerRepository...)   │   │ IMPLEMENT those interfaces│
└──────────────┬────────────┘   └───────────────────────────┘
               ▼
┌───────────────────────────┐
│ FreightFlow.Domain        │  Trailer, WorkOrder, rules.
│ no dependencies at all    │  Pure C#.
└───────────────────────────┘
```

This is called **Clean Architecture** (also "Onion" or "Ports and Adapters"). The one rule that matters: **dependencies point inward, toward the business logic.**

| Layer | Holds | Must NOT contain | FreightFlow examples |
|---|---|---|---|
| **Domain** | Entities, enums, business rules, domain exceptions | Database code, HTTP, UI, NuGet packages | `Trailer.CheckOut()` refuses out-of-service trailers; the `WorkOrder` state machine; `MaintenancePolicy` |
| **Application** | Use cases that coordinate entities; **interfaces** for whatever they need from outside (storage, clock, current user) | EF Core, SQL, HTML | `InspectionService.RecordAsync` records the inspection, opens work orders and saves once |
| **Infrastructure** | Implementations of those interfaces using real technology | Business rules | `TrailerRepository` (EF Core LINQ), `FreightFlowDbContext`, entity configurations |
| **Web** | HTTP endpoints / pages, input validation, view models, `Program.cs` | Business rules, SQL | `Pages/Trailers/Details.cshtml.cs` calls `yard.CheckOutAsync(id)` and shows the result |

**Why bother?** A few reasons you can say out loud in an interview:

- **Testability.** The Application layer depends on `ITrailerRepository`, not on EF Core, so unit tests pass in an in-memory fake and run 63 tests in under a second with no database.
- **Replaceability.** Swapping PostgreSQL for SQL Server touches one line (`UseNpgsql` → `UseSqlServer`). Swapping Razor Pages for a REST API or Blazor touches only the Web project.
- **The rules are in one place.** "Out-of-service trailers can't leave" is written once, in `Trailer.CheckOut`. A web page, an API endpoint or a background job all go through the same method, so nobody can forget the rule.
- **The compiler enforces the boundaries.** Domain has no reference to EF Core, so it *can't* accidentally use it.

**Is this over-engineering for a small app?** It's a fair challenge, and saying so in an interview shows maturity. For a tiny CRUD app, one project is fine. The layers pay off when there are real business rules (we have ~15) and more than one way in (UI, API, scheduled jobs).

---

## 3. The frameworks in play, and what each one does

| Framework / library | Role | Where you see it |
|---|---|---|
| **.NET runtime + BCL** (Base Class Library) | Runs your code; provides collections, LINQ, `async/await`, `TimeProvider`, etc. | Everywhere |
| **ASP.NET Core** | Web framework: the **Kestrel** web server, the middleware pipeline, routing, configuration (`appsettings.json` + environment variables), logging, and the built-in DI container | `Program.cs` |
| **Razor Pages** | Page-based UI on top of ASP.NET Core. Each page is a `.cshtml` template plus a `PageModel` class with `OnGet`/`OnPost` handlers. Includes model binding, validation, tag helpers and anti-forgery tokens. | `src/FreightFlow.Web/Pages` |
| **Microsoft.Extensions.\*** | The building blocks ASP.NET Core is made of, usable in any .NET app: DependencyInjection, Logging, Configuration, Options, Hosting | `AddApplication()`, `ILogger<T>` |
| **Entity Framework Core** | ORM (object-relational mapper): maps C# classes to tables, translates LINQ to SQL, tracks changes, runs migrations | `FreightFlow.Infrastructure/Persistence` |
| **Npgsql** | The PostgreSQL driver (ADO.NET) and the EF Core provider that generates PostgreSQL-flavoured SQL (`ILIKE`, sequences, `timestamptz`) | `UseNpgsql(...)`, `EF.Functions.ILike` |
| **xUnit** | Test framework: `[Fact]` = one test; `[Theory]` + `[InlineData]` = the same test with different inputs | `tests/` |
| **Testcontainers** | Starts a real PostgreSQL in Docker for integration tests and throws it away afterwards | `PostgresFixture.cs` |
| **Bootstrap 5** | CSS framework for the UI (comes with the template) | `_Layout.cshtml` |

**How the pieces stack:** the `dotnet` host starts **ASP.NET Core**. It builds the **DI container** from the registrations in `Program.cs`, starts **Kestrel**, and for each request runs the **middleware pipeline**. Routing hands the request to a **Razor Page**, which gets its **services** from DI. Those services call the **domain** and the **repositories**, and the repositories use **EF Core**, which uses **Npgsql** to talk to **PostgreSQL**.

---

## 4. Following one click through the whole system

Scenario: a yard clerk clicks **Gate check-out** on trailer TRL-1004, which is out of service.

```
Browser ── POST /Trailers/Details/4?handler=CheckOut (+ anti-forgery token cookie/field)
   │
   ▼
Kestrel (web server) → Middleware pipeline, in the order written in Program.cs:
   UseExceptionHandler → UseStatusCodePages → UseHttpsRedirection → UseRouting → UseAuthorization
   │
   ▼
Routing matches Pages/Trailers/Details.cshtml  (@page "{id:int}" → id = 4)
   │   Razor Pages picks the handler from ?handler=CheckOut → OnPostCheckOutAsync
   │   Anti-forgery validation runs automatically for POSTs
   │
   ▼
DI container creates DetailsModel(ITrailerService, IYardService, IWorkshopService, TimeProvider)
   │   → YardService needs ITrailerRepository, IUnitOfWork, ... → which need FreightFlowDbContext
   │   (all Scoped: one shared DbContext for this request)
   │
   ▼
DetailsModel.OnPostCheckOutAsync(4)
   └─► YardService.CheckOutAsync(4)                         [Application]
         ├─► TrailerRepository.GetByIdAsync(4)              [Infrastructure]
         │     └─► EF Core: SELECT ... FROM trailers WHERE id = 4; SELECT ... FROM yard_visits ...
         ├─► trailer.CheckOut(now, user)                    [Domain]
         │     └─► ServiceStatus == OutOfService → throw DomainException("... out of service ...")
         │
   ◄─────┘ exception bubbles up; SaveChanges never runs, so nothing changes in the database
   │
DetailsModel catches DomainException → TempData["Error"] = message → RedirectToPage
   │
Browser follows redirect → GET /Trailers/Details/4 → page renders with the red error banner
```

Two patterns are worth naming:

- **Post/Redirect/Get.** Every successful or failed POST ends in a redirect, so refreshing the page never re-submits the form.
- **Exceptions for rule violations.** The domain throws `DomainException`, and the UI turns it into a message. `NotFoundException` becomes a 404 through one global page filter (`NotFoundExceptionFilter`). The alternative is the *Result pattern* (`Result<T>` with success/error instead of throwing); know that it exists and why some teams prefer it.

---

## 5. Dependency injection (the glue)

**The idea:** a class declares what it needs in its constructor and never creates those things itself.

```csharp
public sealed class YardService(ITrailerRepository trailers, IUnitOfWork unitOfWork,
    TimeProvider time, ICurrentUser currentUser, ILogger<YardService> logger) : IYardService
```

`YardService` has no idea that `ITrailerRepository` is backed by PostgreSQL. In tests it gets a fake; in production the **DI container** supplies the real one, based on the registrations:

```csharp
// FreightFlow.Infrastructure/DependencyInjection.cs
services.AddScoped<ITrailerRepository, TrailerRepository>();
```

**Lifetimes** (a classic interview question):

| Lifetime | One instance per... | Used here for | Why |
|---|---|---|---|
| **Singleton** | application | `TimeProvider`, `ICurrentUser` (demo) | Stateless, or shared safely |
| **Scoped** | HTTP request | `DbContext`, repositories, services | All repositories in one request share one `DbContext`, so one `SaveChanges` commits everything as one transaction |
| **Transient** | every time it's requested | (not used) | Lightweight, stateless helpers |

**The captive-dependency bug:** a singleton that depends on a scoped service would keep one `DbContext` alive forever and share it across users. The integration tests build the container with `ValidateScopes = true` and `ValidateOnBuild = true`, so this mistake fails at startup instead of in production.

**The composition root** is `Program.cs`, the only place that knows every concrete class. Each layer contributes one extension method (`AddApplication()`, `AddInfrastructure(...)`), so `Program.cs` reads like a table of contents.

**Why `TimeProvider` and `ICurrentUser` are injected:** if code calls `DateTimeOffset.UtcNow` directly, a test can't check "a trailer serviced 90 days ago is due". With `TimeProvider`, the tests use `FixedTimeProvider` and move time with `Advance()`. `ICurrentUser` is the same idea: replacing the demo user with real authentication (ASP.NET Core Identity or Microsoft Entra ID) is a one-line change in `Program.cs`.

---

## 6. Entity Framework Core and the database

### 6.1 The core concepts

- **`DbContext`** (`FreightFlowDbContext`) is a unit of work and a session with the database. It **tracks** every entity it loads, and `SaveChangesAsync()` compares the current values to the originals, then emits the `INSERT`/`UPDATE`/`DELETE` statements **in one transaction**.
- **`DbSet<T>`** is a table you can query with LINQ: `db.Trailers.Where(t => t.Type == TrailerType.Reefer)` becomes `SELECT ... WHERE type = 'Reefer'`.
- **Configuration** (`Persistence/Configurations/*.cs`, using the Fluent API) declares table names, max lengths, keys, relationships, indexes and constraints. It's kept *out of* the domain classes, so the domain doesn't depend on EF.
- **Migrations** are generated C# files describing schema changes, and you commit them to Git:

```bash
dotnet ef migrations add AddTireTreadDepth --project src/FreightFlow.Infrastructure --startup-project src/FreightFlow.Web
dotnet ef database update            # apply (the app also does this at startup)
dotnet ef migrations script          # see the SQL — useful for DBA review
dotnet ef migrations remove          # undo the last, unapplied migration
```

### 6.2 Query techniques used in this project (each one is a talking point)

| Technique | Where | What it does |
|---|---|---|
| `Include` / `ThenInclude` | `TrailerRepository.GetByIdAsync` | Eager-load related rows (visits → locations) to avoid the **N+1 query problem** |
| **Filtered include** | `TrailerRepository.SearchAsync` | `Include(t => t.Visits.Where(v => v.DepartedAt == null))` loads only the *active* visit, not years of history |
| `AsSplitQuery()` | `GetByIdAsync` | Two collections joined at once multiply rows (a "cartesian explosion"); split queries run one `SELECT` per collection |
| `AsNoTracking()` | `DashboardQueries` | Read-only queries skip change tracking: faster, less memory |
| Projection to records | `DashboardQueries` | `Select(w => new UrgentWorkOrder(...))` fetches only the needed columns |
| `CountAsync` / `AnyAsync` | everywhere | `SELECT COUNT(*)` / `EXISTS (...)` in the database, never loading rows to count them in C# |
| `GroupBy` + `ToDictionaryAsync` | `CountOpenByMechanicAsync` | `GROUP BY assigned_mechanic_id` |
| Raw SQL | `WorkOrderRepository.NextNumberAsync` | `SqlQuery<long>($"SELECT nextval(...)")` for something LINQ can't express |
| Provider function | `EF.Functions.ILike` | PostgreSQL case-insensitive `LIKE` |

**Seeing the SQL:** `appsettings.Development.json` sets `Microsoft.EntityFrameworkCore.Database.Command` to `Information`, so every SQL statement is printed in the console. Click around the app and watch it. This is the best way to learn what EF actually does.

### 6.3 Relational design (the "SQL base" your friend mentioned)

```
yard_locations 1───0..* yard_visits *───1 trailers 1───* inspections 1───* inspection_items
                                              │                 │
                                              1                 0..1 (source_inspection_id)
                                              │                 │
                                              *─── work_orders ─┘
mechanics 1───0..* work_orders 1───* work_order_history
```

Design decisions worth explaining:

1. **Visits instead of a boolean.** `trailers` has no `is_in_yard` column. Each stay is a row in `yard_visits`, and "in the yard" means *there is a visit with `departed_at IS NULL`*. That gives a full movement history for free (dwell time, who checked it in), and a single source of truth.
2. **Partial unique indexes enforce business rules in the database.**
   `CREATE UNIQUE INDEX ... ON yard_visits (trailer_id) WHERE departed_at IS NULL` means a trailer can have any number of past visits but only **one active visit**. The C# check gives a friendly message; the index catches the **race condition** where two clerks click at the same instant (both C# checks pass because neither has saved yet). `EfUnitOfWork` translates the PostgreSQL error `23505` into a friendly `DomainException`, and an integration test proves it.
3. **Enums as text vs integer.** Categorical enums (`status`, `type`) are stored as readable text (`'InProgress'`), so ad-hoc SQL is understandable. **Priority is stored as an integer** because it's *ordinal*: we `ORDER BY priority DESC` and compare `priority >= 3`. Stored as text it would sort alphabetically: Critical, High, Low, Medium. Wrong.
4. **A sequence for human-friendly numbers** (`WO-1001`). It's safe under concurrency, unlike `SELECT MAX(...) + 1`, which two users could run at once and get the same number.
5. **`CHECK` constraint** on `labor_hours` is defence in depth: the database rejects impossible data even if someone bypasses the app.
6. **Delete behaviour is a business decision.** Deleting a trailer cascades to its visits and inspections, but is **restricted** if it has work orders (maintenance records must be kept).
7. **`timestamptz` everywhere** (C# `DateTimeOffset` in UTC). Never store local times in a database.
8. **snake_case naming** (`SnakeCaseNaming.cs`) follows the PostgreSQL convention, so hand-written SQL needs no quotes.
9. **Indexes match the queries:** `(status, priority)` for the work-order board, `(trailer_id, arrived_at)` for history, unique indexes on natural keys.

`database/schema-reference.sql` is the full schema written out by hand, and `database/practice-queries.sql` has 14 interview-style queries (joins, anti-joins, `GROUP BY`/`HAVING`, `FILTER`, CTEs, window functions `RANK`/`LAG`, date arithmetic, `EXPLAIN ANALYZE`). Work through them against the seeded database until you can write each one without looking.

---

## 7. C# and OOP: how the domain is modelled

| Principle | Where it shows up |
|---|---|
| **Encapsulation** | Entities have `private set` everywhere. You can't write `trailer.ServiceStatus = InService`; you must call `ReturnToService()`. Collections are exposed as `IReadOnlyCollection<T>` over a private `List<T>`. |
| **Invariants in constructors** | `new Trailer("", ...)` throws. An invalid object can never exist. |
| **Aggregates** (DDD term) | `Trailer` owns its `YardVisit`s and `Inspection`s; you change them only through `Trailer`'s methods. `WorkOrder` owns its `History`. |
| **State machine as data** | `WorkOrder.AllowedTransitions` is a dictionary, so "what can happen next?" is answered by reading a table, not by tracing `if` statements. `CanTransitionTo()` also drives which buttons the UI shows. |
| **Policy object** | `MaintenancePolicy` keeps the company's rules (90-day PM interval, which defects are Critical) in one file. |
| **Inheritance (used sparingly)** | `Entity` base class for `Id`. Prefer composition otherwise. |
| **Interfaces + polymorphism** | `ITrailerRepository` has two implementations (EF Core and in-memory). The services can't tell which one they got. |
| **SOLID** | **S**: `WorkOrderIssuer` does one thing. **O**: add a new defect priority in `MaintenancePolicy` without touching services. **L**: either repository works in place of the other. **I**: small, focused repository interfaces. **D**: services depend on abstractions, and `Program.cs` decides the concrete types. |
| **Modern C#** | Primary constructors, records (`CheckInCommand`, `DashboardSummary`), pattern matching (`is { } x`, `switch` expressions), collection expressions (`[]`), nullable reference types (null bugs become compile errors), `async`/`await` with `CancellationToken` everywhere. |

Records vs classes: **records** (`sealed record CheckInCommand(...)`) are for immutable data passed around, such as commands and read models; they get value equality. **Classes** are for entities with identity and behaviour.

---

## 8. Testing strategy

```
           ▲  fewer, slower, more realistic
          ╱ ╲      (manual demo, e2e browser tests: not automated here)
         ╱───╲
        ╱ int ╲    Integration: 5 tests, real PostgreSQL in Docker (Testcontainers)
       ╱───────╲     → mappings work, LINQ translates, constraints stop races, DI wiring valid
      ╱  unit   ╲  Unit: 63 tests, no database, < 1 second
     ╱───────────╲   → every business rule, every state transition, the full workflow
```

- **Domain tests** (`TrailerTests`, `WorkOrderTests`) are plain objects with no setup. They're the fastest and most valuable.
- **Service tests** (`YardServiceTests`, `InspectionToRepairWorkflowTests`, `WorkshopServiceTests`) run the real services wired to fakes by `TestHarness`, the same thing DI does, by hand. `TheCompleteDemoScenario_ArriveInspectRepairDispatch` is your interview demo in code.
- **Integration tests** (`PersistenceTests`) use the real DI container and a fresh PostgreSQL database per test. The concurrency tests open two scopes (two "clerks"), make both pass the C# checks, and assert the database stops the second one.
- Conventions: test names read `Method_Scenario_Expected`, tests follow **Arrange / Act / Assert**, `[Theory]` + `[InlineData]` handle boundary values (89 days not due, 90 due), and they assert on *rejections* as much as successes ("invalid operations were rejected").
- **Hand-written fakes vs mocking libraries** (Moq, NSubstitute): fakes are used here because they behave like a tiny database, which suits repositories. Mocks are better for checking that a call happened (e.g. "an email was sent"). Know both.

---

## 9. Azure DevOps: boards and the CI pipeline

### 9.1 Set up the project (about 15 minutes)

1. Go to **dev.azure.com** → New project "FreightFlow" (private, Git, Agile process).
2. **Repos** → push this repository (`git remote add origin <url>` then `git push -u origin main`).
3. **Boards** → create the work items below. Under the Agile process the hierarchy is **Epic → Feature → User Story → Task**, plus **Bug**.
4. **Pipelines** → New pipeline → Azure Repos Git → select the repo → "Existing Azure Pipelines YAML file" → `/azure-pipelines.yml` → Run.
5. **Repos → Branches → main → Branch policies:** require a pull request and add **Build validation** with this pipeline. Now nothing merges to `main` unless it builds and all tests pass.
6. Link commits to work items by writing `AB#123` in commit messages or PR descriptions; the board then shows the code for each story.

Suggested board (it mirrors how the project was built):

| Epic | Features → example User Stories |
|---|---|
| Yard Management | *Gate operations*: "As a yard clerk, I can check a trailer in so the system knows it's on site" · "...check out a trailer, but not if it is out of service" · *Yard layout*: "...assign a trailer to a parking spot or dock door" · "...see a live yard board" |
| Inspections | "As an inspector, I can record a checklist inspection" · "A failed component automatically opens a work order" |
| Workshop Management | "As a shop supervisor, I can assign a work order to a mechanic" · "As a mechanic, I can start and complete a job with labor hours" · "Every status change is recorded in an audit history" · "Preventive maintenance is generated every 90 days" |
| Platform | "CI pipeline builds and tests every push" · "Integration tests run against real PostgreSQL" · "App runs in Docker" |

Each story gets **acceptance criteria**, and those are exactly your tests. For example, "Given a trailer with an open Critical work order, when the clerk checks it out, then the check-out is refused."

### 9.2 What the pipeline does (`azure-pipelines.yml`)

| Step | Why |
|---|---|
| `trigger: main` / `pr:` | CI on every push; validation on PRs |
| `pool: ubuntu-latest` | Microsoft-hosted agent; free tier minutes; has Docker for Testcontainers |
| `UseDotNet@2` with `useGlobalJson` | Same SDK as your machine |
| `dotnet restore` → `build --no-restore` | Separate steps make failures easier to read; `--no-restore`/`--no-build` avoid redoing work |
| `DotNetCoreCLI@2 test` ×2 with `publishTestResults` | Results show up in the pipeline's **Tests** tab; a failing test fails the build |
| `--collect "XPlat Code Coverage"` + `PublishCodeCoverageResults@2` | A coverage report in the **Code Coverage** tab |
| `dotnet publish` + `PublishPipelineArtifact@1` | The deployable output is stored with the run, ready for a release stage |

**Natural next step (CD):** add a second stage that deploys the artifact to Azure App Service (or pushes the Docker image to Azure Container Registry), gated by an *environment* approval. Being able to describe this is enough for a junior interview.

---

## 10. Generalizing: using this blueprint for any .NET app

Almost every line-of-business application is the same shape: **entities with rules**, **use cases** that change them, **storage**, and a **UI or API**. FreightFlow's structure maps onto any domain:

| FreightFlow | Bank (e.g. a fraud platform) | Clinic | Warehouse |
|---|---|---|---|
| `Trailer` (aggregate) | `Account` | `Patient` | `Bin` / `Pallet` |
| `YardVisit` (history of state) | `Transaction` | `Appointment` | `StockMovement` |
| `Inspection` → auto `WorkOrder` | `Transaction` scored → auto `FraudAlert` | Lab result → auto `FollowUpTask` | Cycle count → auto `Adjustment` |
| `WorkOrder` state machine | `FraudCase`: Open → Investigating → Confirmed/Dismissed | `Referral` workflow | `PickOrder`: Allocated → Picked → Shipped |
| "Out of service → can't dispatch" | "Frozen account → can't transfer" | "Unsigned consent → can't book" | "Quarantined → can't pick" |
| Partial unique index (one active visit) | One active session/card per... | One active admission per patient | One pallet per bin |

### Starting a new project: a checklist

1. `dotnet new sln`, then four `src` projects (Domain, Application, Infrastructure, Web/Api) and two `tests` projects. Add project references **inward only**.
2. Copy `Directory.Build.props`, `Directory.Packages.props`, `global.json` and `.editorconfig`.
3. **Domain first:** entities with private setters, behaviour methods, and a `DomainException`. Write their unit tests immediately.
4. **Application:** one service per use-case area; declare the interfaces it needs (repositories, `IUnitOfWork`, `ICurrentUser`); inject `TimeProvider`. Add an `AddApplication()` extension.
5. **Infrastructure:** `DbContext`, one `IEntityTypeConfiguration<T>` per entity, repositories, and an `AddInfrastructure()` extension. Generate the first migration.
6. **Web:** `Program.cs` calls `AddApplication()` + `AddInfrastructure()`; pages/controllers stay thin (bind → call service → show result).
7. **Tests + pipeline + Dockerfile** from day one, not at the end.

### Common variations you'll meet at work

| You'll see | Instead of | Notes |
|---|---|---|
| **ASP.NET Core Web API** (controllers or Minimal APIs) + a React/Angular frontend | Razor Pages | Only the Web project changes; services are reused as-is. Return DTOs, not entities. |
| **Blazor** | Razor Pages | Interactive C# UI; same services underneath |
| **SQL Server** | PostgreSQL | `UseSqlServer(...)`, plus filtered indexes instead of partial ones (same idea) |
| **Dapper** | EF Core | Hand-written SQL, lightweight; often used for read-heavy reporting next to EF |
| **MediatR / CQRS** | Service classes | One handler class per command/query; adds pipeline behaviours (validation, logging) |
| **FluentValidation** | DataAnnotations | Richer input validation rules |
| **AutoMapper / Mapster** | Manual mapping | Entity ↔ DTO mapping |
| **Hangfire / BackgroundService** | "Generate PM" button | Run `GenerateDuePreventiveMaintenanceAsync` nightly, automatically |
| **ASP.NET Core Identity / Entra ID** | `ConfiguredCurrentUser` | Real login; `[Authorize(Roles = "Supervisor")]` on pages |
| **Serilog + Application Insights** | Console logging | Structured logs searchable in Azure |

---

## 11. Interview talking points

Practise saying each of these in about 60 seconds.

**C# and OOP.** "Entities like `Trailer` and `WorkOrder` protect their own rules: private setters, validation in the constructor, and behaviour methods such as `CheckOut()`, which refuses out-of-service trailers. The work-order lifecycle is a state machine defined as a transition table, and every transition writes an audit entry. Services depend on interfaces, so I could unit-test them with in-memory fakes."

**.NET.** "It's a layered solution: Domain, Application, Infrastructure and Web, with dependencies pointing inward. `Program.cs` is the composition root: it registers services in the built-in DI container, and the DbContext, repositories and services are scoped per request so one `SaveChanges` commits everything atomically. A request goes Kestrel → middleware → routing → Razor Page handler → application service → domain method → repository → EF Core → PostgreSQL."

**SQL.** "Trailers, yard visits, locations, inspections and work orders are normalized with foreign keys. Instead of an `is_in_yard` flag I store visits, so an active visit is `departed_at IS NULL`. Partial unique indexes on that condition guarantee one active visit per trailer and one trailer per location, even under concurrent requests. I store priority as an integer because it's ordinal, and I used a sequence for work-order numbers."

**Testing.** "63 unit tests cover each rule and the full arrive → inspect → repair → dispatch workflow, and many of them assert that invalid operations are *rejected*. Integration tests run against real PostgreSQL in Docker with Testcontainers: they prove the mappings and queries work, and simulate two clerks racing to check in the same trailer to show the database stops the second one."

**Azure DevOps.** "I organized the work as Epics, Features and User Stories with acceptance criteria that became my tests. The YAML pipeline runs on every push: restore, build, unit and integration tests, publishes test results and coverage, then publishes the web app as an artifact. A branch policy requires the build to pass before a PR can merge."

**Questions to expect, with short answers:**

- *Scoped vs singleton vs transient?* See §5. Mention the captive-dependency bug.
- *What's the N+1 problem?* Loading a list, then one query per item for related data. Fix it with `Include` or projection.
- *Why not put business logic in the page/controller?* It would be duplicated across UI, API and jobs, and it couldn't be tested without HTTP.
- *How do you handle concurrency?* Unique constraints for invariants (shown here). For "last write wins" problems, use **optimistic concurrency** with a row version; in PostgreSQL that's the `xmin` system column, which EF Core maps as a concurrency token.
- *Tracking vs no-tracking?* Track when you'll modify and save; use `AsNoTracking` for read-only screens.
- *How would you deploy it?* `dotnet publish` or the Docker image → Azure App Service or Container Apps, with the connection string from Key Vault or app settings, and migrations applied by the pipeline or at startup.
- *What would you improve?* Authentication and roles, optimistic concurrency on work orders, background PM scheduling, a REST API for the drivers' mobile app, paging on the lists. Naming improvements unprompted shows judgement.

---

## 12. Make it yours: rebuild order and extension exercises

The way to *own* this code is to rebuild it yourself in the same order it was designed, then extend it. Use this repo as the answer key.

**Rebuild order** (each step compiles and has tests before the next):

1. Solution skeleton + `Directory.Build.props` (§1).
2. `Domain/Yard`: `Trailer`, `YardVisit`, `YardLocation` + `TrailerTests`.
3. `Domain/Workshop`: `WorkOrder` state machine, `MaintenancePolicy` + `WorkOrderTests`.
4. `Application`: the repository interfaces, then `YardService`, `WorkOrderIssuer`, `InspectionService`, `WorkshopService`, plus the in-memory fakes and service tests.
5. `Infrastructure`: `DbContext`, configurations, repositories → first migration → look at the generated SQL.
6. `Web`: `Program.cs`, then one page at a time (Trailers list → Details → Check-in → Inspection → Work orders → Dashboard).
7. Integration tests, Docker and the pipeline.

**Extension exercises** (each adds a real business rule, and each is worth talking about):

1. **Mechanic workload cap.** A mechanic can't have more than 3 jobs In Progress. (Needs a repository query in `WorkshopService.StartAsync`, plus a test.)
2. **Tire management.** Record tread depth per tire position during inspection; a reading below a configurable minimum auto-creates a Tire Service work order. (New entity, new migration.)
3. **Location move history.** Keep every move within a visit instead of overwriting the location. (A `YardMove` table; a new report: "how many times was this trailer shunted?")
4. **Optimistic concurrency.** Map PostgreSQL's `xmin` as a concurrency token on `WorkOrder`; two supervisors editing the same work order → the second gets "someone else changed this".
5. **REST API.** Add `FreightFlow.Api` with Minimal API endpoints (`GET /api/trailers/{id}`, `POST /api/trailers/{id}/check-out`) reusing the same services. This proves the layering works.
6. **Nightly PM job.** A `BackgroundService` that calls `GenerateDuePreventiveMaintenanceAsync` every night at 02:00.
7. **Login and roles.** ASP.NET Core Identity; only Supervisors may cancel work orders. Replace `ConfiguredCurrentUser` with one that reads `HttpContext.User`.
8. **CD stage.** Deploy the pipeline artifact to an Azure App Service free tier.
