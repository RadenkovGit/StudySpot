# StudySpot

[![CI](https://github.com/RadenkovGit/StudySpot/actions/workflows/ci.yml/badge.svg)](https://github.com/RadenkovGit/StudySpot/actions/workflows/ci.yml)

StudySpot is an ASP.NET Core MVC web application for finding good places to study and keeping track of the time spent studying in them.

**Live Demo: [http://studyspot.flyasp.net](http://studyspot.flyasp.net)**

## Table of contents

- [Overview](#overview)
- [Features](#features)
- [Roles and permissions](#roles-and-permissions)
- [Technologies](#technologies)
- [Architecture and design](#architecture-and-design)
- [Database](#database)
- [Validation and security](#validation-and-security)
- [Getting started](#getting-started)
- [Creating the first administrator](#creating-the-first-administrator)
- [Application walkthrough](#application-walkthrough)
- [Testing and coverage](#testing-and-coverage)
- [Continuous integration](#continuous-integration)
- [Deployment](#deployment)
- [Known limitations](#known-limitations)

## Overview

Students rarely study in one place. A library may be quiet but lack power outlets, a cafe may be fine for half an hour but not for an afternoon, and after a few weeks it is hard to say where the time went.

StudySpot addresses this in two ways:

- A **catalog of study places**, each with its location, type, Wi-Fi and power availability and notes. A place is private by default and can be shared with everyone, after which other users can rate and review it.
- A **personal study log**: study sessions recorded per place, with history, weekly goals and statistics.

It is intended for students and anyone else who studies or works in changing locations.

## Features

### Accounts

- Registration with email and password, sign-in with an optional "Remember me", and sign-out.
- Temporary lockout and rate limiting on sign-in.

### Study places

- Create, view, edit and delete your own places.
- Each place is **private** (visible only to its owner) or **public** (visible to everyone, including anonymous visitors).
- Search by name or location.
- Filter by place type, Wi-Fi, power outlets and minimum average rating (3, 4 or 4.5). Signed-in users can also show only their own places or only their favorites.
- Sort by name (both directions), highest rating or number of reviews.
- Add any visible place to your **favorites** and see them in a separate list.

### Study sessions

- Record a session with a place, date, duration (5 to 600 minutes) and optional notes.
- View your history, filter it by place and date range, and sort it by date or duration.
- The number of matching sessions and their total duration cover all matches, not only the current page.
- Edit and delete sessions; the list returns to the same filters and page.

### Weekly goals and statistics

- One study goal per week (Monday to Sunday), from 5 minutes up to 168 hours.
- Progress is calculated from your recorded sessions. Goals of past weeks are read-only.
- Statistics for this week, this month, the last 30 days or all time: total time, number of sessions, average and longest session duration, study days, places used, time per weekday and the top five places by total study time.
- Signed-in users get a personalized homepage with this week's summary, goal progress and the latest sessions. Visitors see an introduction.

### Reviews and reports

- Rate (1 to 5) and review a public place owned by another user, or a public sample place without an owner. One review per user per place, which its author can edit or delete.
- Other users do not see who wrote a review.
- Report another user's review with a reason and optional details.

### Administration

- Dashboard with application-wide totals and the number of public places per type.
- Management of place types: add, rename and delete (a type in use, or the last remaining type, cannot be deleted).
- Review moderation: a queue of reported reviews, their reports, and the choice to dismiss the reports or delete the review.

Long lists (places, favorites, sessions, goals, reviews, place types and reports) are paginated, 10 items per page.

## Roles and permissions

| Action | Anonymous visitor | User | Administrator |
|---|:---:|:---:|:---:|
| Browse, search and filter public places; read their reviews | Yes | Yes | Yes |
| Register and sign in | Yes | — | — |
| Create places; edit and delete **own** places | No | Yes | Yes |
| Manage **own** sessions, favorites and goals; view own statistics | No | Yes | Yes |
| Review a public place of another user or an ownerless sample place; report another user's review | No | Yes | Yes |
| See another user's private places, sessions, favorites or goals | No | No | No |
| Dashboard, place types and review moderation | No | No | Yes |

Every registered account has the `User` role. An administrator account has both `User` and `Administrator`.

**Ownership and privacy rules**

- Only the owner can edit or delete a place. The sample places have no owner, so nobody can change them.
- Sessions, favorites and goals are always private, also when they refer to a public place.
- A request for a record that belongs to someone else, or for a private place of another user, is answered as if it did not exist (usually "Page not found").
- The `Administrator` role grants **no access to other users' private data**. The dashboard shows totals only, and moderation is limited to reviews of public places. Moderators see the reported review and its reports, but not who wrote the review or who reported it.
- A public place cannot be made private once another user has recorded a session there or it has a review.
- A place cannot be deleted while it has sessions of other users, legacy sessions without an owner, or any review.

## Technologies

| Area | Technology |
|---|---|
| Platform | .NET 10, C# |
| Web | ASP.NET Core MVC with Razor views |
| Data access | Entity Framework Core 10.0.16 |
| Database | Microsoft SQL Server 2019 or newer (LocalDB for development) |
| Identity | ASP.NET Core Identity 10.0.16 |
| User interface | Bootstrap 5.3.3, jQuery 3.7.1, jQuery Validation 1.21.0 with Unobtrusive Validation 4.0.0 |
| Tests | NUnit 4.6.1, NUnit3TestAdapter 6.4.0, NUnit.Analyzers 4.15.0, Microsoft.NET.Test.Sdk 18.13.0 |
| Test infrastructure | Microsoft.AspNetCore.Mvc.Testing 10.0.16, SQLite provider for EF Core 10.0.16, coverlet.collector 10.1.1 |
| Tooling | `dotnet-ef` 10.0.16 (local tool), GitHub Actions |

## Architecture and design

StudySpot is a single MVC web project with a separate test project.

```text
Request → Controller → Service → EF Core DbContext → SQL Server
             ↓
        Razor view  ← ViewModel
```

### Layers

- **Controllers** handle HTTP concerns: routing, model state, authorization attributes, redirects and status codes. They take the current user's id from the authentication cookie and pass it to the services.
- **Services** contain the business rules and the database queries. Each data service has an interface and is registered with the built-in **dependency injection** container with a scoped lifetime. Outcomes that a controller has to react to are returned as result enums rather than exceptions.
- **Entities** (`Data/Entities`) describe what is stored. **ViewModels** describe what a form accepts and what a page shows, so entities are never bound directly to requests.
- **Razor views** use a shared layout, `Scripts` sections for client-side validation, and partial views for reused parts such as form fields, pagination, status messages and goal progress.
- **The `Admin` area** holds the administration controllers and views. They inherit from one abstract `AdminController`, which carries the area name and the role check.

| Controllers | Services |
|---|---|
| `Account` | `AccountService`, `LoginConcurrencyLimiter` |
| `StudyPlaces`, `Favorites` | `StudyPlaceService`, `FavoriteService` |
| `Reviews`, `ReviewReports` | `ReviewService`, `ReviewReportService` |
| `StudySessions`, `StudyGoals`, `Statistics`, `Home` | `StudySessionService`, `StudyGoalService`, `StudyStatisticsService` |
| `Admin/Dashboard`, `Admin/PlaceTypes`, `Admin/ReviewReports` | `AdminDashboardService`, `PlaceTypeService`, `ReviewModerationService` |

`AdministratorProvisioningService` backs the `create-admin` terminal command.

### Design decisions

| Decision | Reason |
|---|---|
| Services use the `DbContext` directly, without a repository layer | EF Core already provides a unit of work and composable queries; another layer would add indirection without behavior. |
| Ownership and visibility are query filters in one place (`Data/OwnershipExtensions.cs`) | The rule is applied by the database query itself, before search, sorting, counting and paging. |
| Filtering, sorting, aggregation and pagination run in the database | Only the rows of the requested page are loaded, and totals cover the whole result. |
| Every sort order ends with a unique column | Items with equal values do not move between pages. |
| Deletes are restricted where the data belongs to someone else and cascade only for bookmarks, reports and goals | One user's action cannot silently remove another user's sessions or reviews. |
| The current date comes from an injected `TimeProvider` in goals and statistics | Week boundaries can be tested with a fixed clock. |
| The first administrator is created by a terminal command | No default account or password exists in the code or the database. |

### Concurrency

Several rules involve a check followed by a write. They are protected in the database rather than in memory:

- Operations such as adding a review or deleting a place or place type run in a transaction and first lock the affected row with an update that changes nothing. Deleting a place type locks all place types, so that simultaneous deletions cannot remove the last one.
- Recording and editing a session uses a repeatable-read transaction, so the place cannot be hidden or deleted between the check and the write.
- Unique indexes are the final guard against duplicates (one review per user and place, one report per user and review, one goal per user and week).
- A moderator's decision carries what the moderator saw (number of reports, latest report and last edit). If the review or its reports changed in the meantime, nothing is done and the current state is shown.

The one in-memory exception is sign-in: attempts for the same account are processed one at a time within an application instance, so that parallel attempts cannot get around the lockout counter.

### Project structure

```text
StudySpot.sln
├── StudySpot/
│   ├── Areas/Admin/     Administration controllers and views
│   ├── Commands/        The create-admin terminal command
│   ├── Common/          Constants and small shared helpers
│   ├── Controllers/     MVC controllers
│   ├── Data/            DbContext, entities, ownership filters, seeding
│   ├── Migrations/      EF Core migrations
│   ├── Services/        Business logic and service interfaces
│   ├── ViewModels/      Form and display models
│   ├── Views/           Razor views, layout and partial views
│   ├── wwwroot/         Styles, scripts and client libraries
│   └── Program.cs       Service registration and request pipeline
├── StudySpot.Tests/     NUnit tests
├── .github/workflows/   Continuous integration
└── dotnet-tools.json    Local dotnet-ef tool
```

## Database

### Entities

| Entity | Purpose |
|---|---|
| `ApplicationUser` | An account; extends the Identity user. |
| `PlaceType` | A kind of place, such as Library or Cafe. Names are unique. |
| `StudyPlace` | A place to study, private or public, usually with an owner. |
| `StudySession` | Time studied by a user at a place on a date. |
| `Favorite` | A user's bookmark of a place. |
| `Review` | A user's rating and comment for a public place. |
| `ReviewReport` | A pending request to moderate a review. |
| `StudyGoal` | A user's target study time for one week. |

The Identity tables (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` and the related claim, login and token tables) are part of the same database.

### Entity relationship diagram

```mermaid
erDiagram
    APPLICATIONUSER |o--o{ STUDYPLACE : owns
    APPLICATIONUSER |o--o{ STUDYSESSION : records
    APPLICATIONUSER ||--o{ FAVORITE : saves
    APPLICATIONUSER ||--o{ REVIEW : writes
    APPLICATIONUSER ||--o{ REVIEWREPORT : submits
    APPLICATIONUSER ||--o{ STUDYGOAL : sets
    APPLICATIONUSER }o--o{ IDENTITYROLE : "has (AspNetUserRoles)"
    PLACETYPE ||--o{ STUDYPLACE : classifies
    STUDYPLACE ||--o{ STUDYSESSION : hosts
    STUDYPLACE ||--o{ FAVORITE : "is saved as"
    STUDYPLACE ||--o{ REVIEW : receives
    REVIEW ||--o{ REVIEWREPORT : "is reported in"

    APPLICATIONUSER {
        string Id PK
        string UserName
        string Email
    }
    IDENTITYROLE {
        string Id PK
        string Name
    }
    PLACETYPE {
        int Id PK
        string Name UK
    }
    STUDYPLACE {
        int Id PK
        string Name
        string Location
        string Notes "optional"
        bool HasWifi
        bool HasPowerOutlets
        bool IsPublic
        int PlaceTypeId FK
        string OwnerId FK "optional"
    }
    STUDYSESSION {
        int Id PK
        int StudyPlaceId FK
        string OwnerId FK "optional"
        date Date
        int DurationMinutes
        string Notes "optional"
    }
    FAVORITE {
        string UserId PK, FK
        int StudyPlaceId PK, FK
        datetime CreatedOnUtc
    }
    REVIEW {
        int Id PK
        int StudyPlaceId FK
        string UserId FK
        int Rating
        string Comment
        datetime CreatedOnUtc
        datetime ModifiedOnUtc "optional"
    }
    REVIEWREPORT {
        int Id PK
        int ReviewId FK
        string ReporterId FK
        int Reason
        string Details "optional"
        datetime CreatedOnUtc
    }
    STUDYGOAL {
        int Id PK
        string UserId FK
        date WeekStartDate
        int TargetMinutes
    }
```

`Review` is also unique on `(UserId, StudyPlaceId)`, `ReviewReport` on `(ReporterId, ReviewId)` and `StudyGoal` on `(UserId, WeekStartDate)`.

The owner of a place or session is optional only for the sample places and for records created before user accounts were added to the application.

### Deletion rules

| When this is deleted | Related data |
|---|---|
| A place | Its favorites are removed by cascade. The database restricts deletion while sessions or reviews exist; the application deletes the owner's own sessions first and refuses if other users' sessions, legacy sessions without an owner, or any review exist. |
| A place type | Restricted while places use it. |
| A review (by its author or a moderator) | Its reports are removed by cascade. |
| A user account | Favorites, reports and goals cascade; owned places, sessions and reviews restrict the deletion. The application does not offer account deletion. |

### Migrations

The schema is managed by EF Core migrations in `StudySpot/Migrations`:

| Migration | Change |
|---|---|
| `InitialCreate` | Place types, places and sessions |
| `SeedPlaceTypesAndPlaces` | Initial reference and sample data |
| `AddIdentity` | ASP.NET Core Identity tables |
| `AddOwnershipAndVisibility` | Owners and the public/private flag |
| `AddFavorites` | Favorites |
| `AddReviews` | Reviews |
| `AddStudyGoals` | Weekly goals |
| `AddReviewReports` | Review reports |

Migrations are applied explicitly (see [Getting started](#getting-started)); the application does not apply them on startup.

### Seeded data

| Data | Added by | Content |
|---|---|---|
| Place types | Migration | Library, Cafe, University, Home, Other |
| Sample places | Migration | Four public places without an owner |
| Roles | Application startup, if missing | `User`, `Administrator` |
| User accounts | **Not seeded** | Created by registration or by the [`create-admin` command](#creating-the-first-administrator) |

No sessions, reviews, favorites or goals are seeded.

## Validation and security

### Validation

Input is checked at three levels:

1. **In the browser:** unobtrusive jQuery validation generated from the view models' data annotations, HTML input limits, and two small custom rules (trimmed text length and the total of a goal entered as hours and minutes).
2. **On the server:** data annotations and `ModelState`, trimming of text on binding, and checks in controllers and services, for example that a chosen place is visible to the user or that a session date lies between 1 January 2000 and today. Server validation does not depend on the browser checks.
3. **In the database:** required columns, maximum lengths, foreign keys, unique indexes and check constraints for session duration, review rating and comment length, report reason, goal target and goal week start.

Some rules, such as the allowed date range of a session or the ban on reviewing your own place, are enforced by the application only.

### Security measures

| Concern | Implementation |
|---|---|
| Authentication | ASP.NET Core Identity with cookie authentication. Passwords are hashed by the Identity password hasher and need at least 8 characters with an uppercase letter, a lowercase letter and a digit. |
| Authorization | `[Authorize]` on user features and `[Authorize(Roles = "Administrator")]` on the whole admin area. Hiding a menu link is never the only protection. |
| Resource ownership | Queries and updates are filtered by the signed-in user's id. The owner is never taken from form data. |
| Parameter tampering | Requests bind to view models; values that the user must not set are excluded from binding or assigned on the server. Invalid identifiers and filter values are rejected or replaced by defaults. |
| Cross-site request forgery | Every `POST` action validates an antiforgery token, including sign-out. |
| Cross-site scripting | User text is rendered through Razor's HTML encoding; the views do not use `Html.Raw`. |
| SQL injection | Data access goes through EF Core LINQ, which parameterizes values. The application does not build SQL from user input. |
| Open redirects | The return address after sign-in is followed only if it is local. |
| Brute-force sign-in | An account is locked for 15 minutes after 5 failed attempts, and sign-in requests are limited to 10 per minute per client address (HTTP 429). The failure message does not reveal whether an account exists or is locked. |
| Transport | HTTPS redirection, and HSTS outside the Development environment. |

These measures address common risks; they are not a security audit. See also [Known limitations](#known-limitations).

### Error handling

Custom pages exist for "Page not found" (404), rejected requests such as an expired antiforgery token (400), too many sign-in attempts (429), access denied (403) and server errors (500). Unexpected exceptions lead to the custom error page outside the Development environment; in Development the framework's detailed exception page is shown instead.

## Getting started

All commands are written for PowerShell and are run from the repository root unless stated otherwise.

### Prerequisites

- [Git](https://git-scm.com/downloads)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- SQL Server LocalDB 2019 or newer with the `MSSQLLocalDB` instance (installed with Visual Studio or SQL Server Express), or another SQL Server 2019 or newer instance

LocalDB is available on Windows only. The setup has not been tested on Linux or macOS.

### Install and run

1. Clone the repository:

   ```powershell
   git clone https://github.com/RadenkovGit/StudySpot.git
   cd StudySpot
   ```

2. Restore the local `dotnet-ef` tool and the NuGet packages:

   ```powershell
   dotnet tool restore
   dotnet restore StudySpot.sln
   ```

3. Create the database and apply the migrations:

   ```powershell
   dotnet ef database update --project StudySpot
   ```

4. Start the application:

   ```powershell
   dotnet run --project StudySpot --launch-profile http
   ```

   Open http://localhost:5189. Press `Ctrl+C` to stop.

To use HTTPS, trust the ASP.NET Core development certificate once and start the `https` profile, which listens on https://localhost:7277 and http://localhost:5189:

```powershell
dotnet dev-certs https --trust
dotnet run --project StudySpot --launch-profile https
```

### Database configuration

The default connection string in `StudySpot/appsettings.json` uses LocalDB with Windows authentication:

```text
Server=(localdb)\MSSQLLocalDB;Database=StudySpotDb;Trusted_Connection=True
```

With LocalDB, no environment variables or other settings are required.

To use another server or database name, set `ConnectionStrings__DefaultConnection` instead of editing the file. Set it in the same terminal before the migration and run commands:

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=localhost;Database=StudySpotDb;Trusted_Connection=True;TrustServerCertificate=True"
dotnet ef database update --project StudySpot
dotnet run --project StudySpot --launch-profile http
```

`TrustServerCertificate=True` accepts the certificate of a local development server without validation; do not use it for a production server. Keep credentials out of source control.

### Common problems

| Problem | What to do |
|---|---|
| The LocalDB instance cannot be found or started | List instances with `sqllocaldb info`, then run `sqllocaldb create MSSQLLocalDB` if it is missing and `sqllocaldb start MSSQLLocalDB`. |
| `Cannot create file '…\StudySpotDb.mdf' because it already exists` | A database file with that name is left from another database or instance. Keep the file and use a different database name through the environment variable above. |
| The application stops at startup with a database error | The database is missing or not migrated. Run step 3 with the same connection string. |
| The browser warns about the HTTPS certificate | Run `dotnet dev-certs https --trust` and restart the browser. |
| `Failed to determine the https port for redirect` in the log | Expected with the `http` profile; the application keeps serving HTTP. |
| Port 5189 is already in use | Add `--urls http://localhost:5200` (or another free port) to the `dotnet run` command. |

## Creating the first administrator

No administrator account exists after installation. Create one with:

```powershell
dotnet run --project StudySpot --launch-profile http -- create-admin
```

If the application is already running locally, stop it first (`Ctrl+C`): the command builds the project, and the running application can lock the build files.

The command asks for an email address and a password (twice), creates the account and exits without starting the web server.

- It works **only in the Development environment**, which the `http` launch profile sets.
- It needs an **interactive terminal**: input and output must not be redirected or piped.
- The email address must be **new**. An existing account is never changed or promoted.
- It creates only the **first** administrator. If one exists, nothing is changed.
- The password follows the registration rules and is not shown while typing. `Escape` or `Ctrl+C` cancels.
- Migrations must already be applied. Set the same connection string as for the application if you use a custom one.

Then start the application, sign in at `/Account/Login` with the new account and open **Admin** in the navigation bar (or go to `/Admin`).

## Application walkthrough

This short tour covers the main features with two ordinary accounts (User A and User B) and an administrator. Use a normal browser window for one account and a private window for another.

1. **Set up.** Create the administrator as described above and start the application.
2. **Visitor.** Before signing in, browse the sample places, search and filter them, and open one.
3. **User A.** Register. Create one public and one private place. Record a few sessions on different days, create a weekly goal, and mark a place as a favorite. Look at the homepage, **Statistics** and the filtered session history.
4. **User B.** Register in the other window. Check that A's private place is not listed. Open A's public place, record a session and add a review.
5. **Privacy and ownership.** As A, try to make the public place private: the application refuses, because B has used and reviewed it.
6. **Report.** As A, report B's review.
7. **Administrator.** Sign in, check the dashboard totals and open the review reports. Inspect the report, then either dismiss it or delete the review.
8. **Place types.** As the administrator, add and rename a type, and try to delete one that is in use.
9. **Access control.** As an ordinary user, open `/Admin` (access denied), and open a non-existing address such as `/no-such-page` (custom 404 page).

Pagination appears once a list has more than 10 items.

## Testing and coverage

The solution has **1294 automated tests**, written with NUnit. The count includes each case of the parameterized tests.

| Folder | Tests | What they cover |
|---|---:|---|
| `Services` | 481 | Business rules and queries of the services, including simulated races |
| `Http` | 549 | Integration tests that send real HTTP requests through the whole application |
| `ViewModels` | 171 | Validation, parsing and calculations of the view models |
| `Commands` | 38 | The `create-admin` command and terminal input |
| `Controllers` | 35 | Controllers called directly, without the web pipeline |
| `Identity` | 20 | Identity configuration and role seeding |

The HTTP tests use `WebApplicationFactory<Program>`, so routing, filters, authentication, authorization, antiforgery and views take part.

### Test isolation and SQLite

The tests do not use SQL Server and do not touch your database. Each test works with its own SQLite database, in memory or, for a few concurrency tests, in a temporary file. The schema is created from the EF Core model, and the HTTP tests replace the configured connection string.

SQLite differs from SQL Server, so the tests do **not** verify:

- the migrations themselves;
- SQL Server collation (for example, case-insensitive comparison) and column length limits;
- SQL Server locking, isolation and deadlock behavior;
- the SQL Server form of the two check constraints that are written differently for the two databases.

### Running the tests

```powershell
dotnet test StudySpot.sln
```

To run a part of the suite, for example only the service tests:

```powershell
dotnet test StudySpot.sln --filter "FullyQualifiedName~StudySpot.Tests.Services"
```

### Coverage

Collect coverage for everything (Cobertura XML under `TestResults/`, which is ignored by Git):

```powershell
dotnet test StudySpot.sln --configuration Release --collect "XPlat Code Coverage" --results-directory TestResults
```

For the service layer only:

```powershell
dotnet test StudySpot.sln --configuration Release --collect "XPlat Code Coverage" --results-directory TestResults/services -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include="[StudySpot]StudySpot.Services.*"
```

The command writes `coverage.cobertura.xml`; the totals are in the attributes of its root element.

Measured with the full test suite in the Release configuration:

| Scope | Line coverage | Branch coverage |
|---|---:|---:|
| **Service layer** (`StudySpot/Services`) | **100%** (1018/1018) | **100%** (198/198) |
| Controllers, including the admin area | 98.6% (647/656) | 96.9% (312/322) |
| `create-admin` command and terminal | 80.3% (53/66) | 94.7% (36/38) |
| Application code without migrations and views | 98.6% (2402/2435) | 96.3% (686/712) |
| Default report: everything, unfiltered | 36.6% (2805/7655) | 90.7% (1494/1648) |

About the scope:

- The service figure describes the service layer only, not the whole application.
- One line in the handling of simultaneous reports is reached only when requests actually overlap, so a run can report 1017/1018 lines and 197/198 branches for the services.
- The default report includes the generated EF Core migrations (4814 lines, never executed by the tests because SQLite schemas are created from the model). This is why its line coverage is much lower. It also includes compiled Razor views.
- The rows for controllers, the command and the code without migrations and views are subsets of the default report, grouped by source folder.
- The test project itself is not measured.
- Coverage shows which code ran, not that every behavior is checked.

## Continuous integration

The [CI workflow](.github/workflows/ci.yml) runs on GitHub Actions; its runs are listed on the [Actions page](https://github.com/RadenkovGit/StudySpot/actions/workflows/ci.yml).

- **Triggers:** pushes to `main`, pull requests targeting `main`, and manual runs.
- **Environment:** `windows-latest` with the .NET 10 SDK, read-only repository permissions.
- **Steps:** restore, Release build, all tests with code coverage.
- **Artifacts:** `test-results` (TRX) and `code-coverage` (Cobertura XML), also uploaded when tests fail.

A newer run for the same branch cancels the older one. The `code-coverage` artifact is the unfiltered default report described above. The workflow does not enforce a coverage threshold and does not deploy anything.

## Deployment

StudySpot is hosted on MonsterASP.NET at [http://studyspot.flyasp.net](http://studyspot.flyasp.net) and uses a remote Microsoft SQL Server database with the EF Core migrations applied.

**The hosted demonstration currently uses HTTP, so traffic is not encrypted. It is intended for educational evaluation.** So far, only successful application startup and homepage accessibility have been confirmed; the other functionality has not been fully tested in production.

The steps below describe what hosting the application requires.

### 1. Publish

```powershell
dotnet publish StudySpot/StudySpot.csproj --configuration Release --output publish
```

The `publish` folder is ignored by Git. The host needs the ASP.NET Core 10 runtime.

### 2. Prepare the database

Create an empty SQL Server 2019+ database, then apply the migrations before the first start. One way is to generate an idempotent script and run it with `sqlcmd`:

```powershell
dotnet ef migrations script --idempotent --project StudySpot --output artifacts/migrate.sql
sqlcmd -S "<server>" -d "<database>" -I -b -i artifacts/migrate.sql
```

The `-I` switch is required: it turns on quoted identifiers, which the filtered indexes of Identity need. Back up an existing database before applying migrations.

The roles are created when the application starts, so the database account needs permission to read and write the data.

### 3. Run

Provide the settings through environment variables or the host's secret store, and start the application from the publish folder:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:ConnectionStrings__DefaultConnection = "<production connection string>"
cd publish
dotnet StudySpot.dll --urls http://localhost:8080
```

This example listens on plain HTTP, which is suitable only behind an HTTPS endpoint or for a local check.

### Production configuration

- **HTTPS:** serve the application over HTTPS, either with a certificate in Kestrel/IIS or through a reverse proxy.
- **Reverse proxy:** the application does not configure the Forwarded Headers middleware. Behind a separate reverse proxy (unlike IIS in-process hosting) it therefore sees the proxy's address and connection scheme, and all users share one sign-in rate limit. `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` enables forwarding, but trusts any sender, so use it only when the application can be reached through the proxy alone; otherwise configure the known proxies in code.
- **Allowed hosts:** replace the default `AllowedHosts` value `*` with your host names (environment variable `AllowedHosts`).
- **Data Protection keys:** make sure the host persists them. If they are lost on restart or differ between instances, sign-in cookies and antiforgery tokens stop working.
- **Database account:** use a dedicated account with the least permissions needed, and do not store its credentials in the repository.
- **Server time zone:** it determines what "today" and "this week" mean for all users.
- **First administrator:** `create-admin` is limited to Development. For a hosted database, run it from a trusted machine with the source code, with `ConnectionStrings__DefaultConnection` pointing to that database.

## Known limitations

- There is no email confirmation, password reset, password change, account deletion, two-factor authentication or external sign-in.
- The admin area has no user management. Further administrators cannot be appointed in the application.
- Registration reports that an email address is already in use, so it reveals whether an account exists. Only sign-in is rate limited, not registration.
- Sign-in limits are kept in the memory of one application instance and are not shared between instances.
- The sample places cannot be edited or deleted, and administrators cannot manage other users' places.
- Moderation keeps no audit log and cannot block users. Dismissing reports deletes them, so the same review can be reported again.
- Dates follow the time zone of the server, not of each user.
- Search case sensitivity follows the database collation (case-insensitive with the SQL Server default).
- The interface is in English only, and there is no public API.
- Automated tests run against SQLite, so SQL Server-specific behavior is not covered by them.
