# Dynamics 365 Workbench

A .NET 8 Blazor web app for moving Power Platform solutions between Dataverse environments and source control, from one place.

It lets you:

- **list and export** the unmanaged solutions in a Dataverse environment,
- **unpack** an exported solution into source control, with its own feature branch and pull request,
- **browse and compare** the unpacked solution files across versions,
- **pack and import** a solution back into an environment, and keep an audit trail of every import.

The source-control side lives in a separate repo, [Power Platform ALM](https://github.com/messat/power-platform-alm). It holds the unpacked solutions and the PowerShell scripts this app runs.

## Demo

<a href="https://www.youtube.com/watch?v=sxlTpkVnTCM"><img src="https://img.youtube.com/vi/sxlTpkVnTCM/maxresdefault.jpg" alt="Dynamics 365 Workbench demo video" width="640"></a>

The video walks through the full flow: exporting a solution from an environment, unpacking and pushing it to source control, comparing versions in Solution Explorer, and importing it back into an environment.

## About this repository

This GitHub repository is a snapshot of the working repo, which lives in Azure DevOps. That's why the app and scripts refer to Azure DevOps branches and pull requests.

## How it works

```mermaid
flowchart LR
    USER(["Signed-in user<br/>(Entra ID)"])
    ENV[("Dataverse<br/>environment")]

    subgraph WB["Dynamics 365 Workbench (this repo)"]
        TS["Tenant Solutions page<br/>list + export"]
        HOME["Home page<br/>upload zip + commit message"]
        SE["Solution Explorer<br/>browse + compare"]
        IMP["Import dialog<br/>pack + import + track"]
        DB[("Audit database<br/>SQL Server")]
    end

    subgraph ALM["Power Platform ALM repo"]
        UNPACK["Unpack-And-Push.ps1"]
        PACK["Pack-Solution.ps1"]
        SOL[("solutions/<br/>one folder per solution")]
    end

    ADO["Azure DevOps<br/>feature branch + PR into develop"]

    USER --> TS
    ENV -- "Web API: list + export" --> TS
    TS -- "zip" --> HOME
    HOME -- "runs" --> UNPACK
    UNPACK --> SOL
    UNPACK -- "commit + push" --> ADO
    SOL -- "read files" --> SE
    SE --> IMP
    IMP -- "runs" --> PACK
    PACK -- "zip" --> IMP
    IMP -- "Web API: import" --> ENV
    IMP -- "log + status" --> DB
```

### 1. Exporting a solution

The **Tenant Solutions** page connects to a Dataverse environment with an app registration (client credentials) and lists its unmanaged solutions. Each row has an **Export** button that downloads the solution as an unmanaged zip through the Dataverse Web API (`ExportSolution`). You can also override the environment URL for the current session.

### 2. Getting it into source control

On the **Home** page you upload that zip and enter a commit message. The app saves the zip, then runs `Unpack-And-Push.ps1` in the Power Platform ALM repo (through the small `Automation/Invoke-AlmUnpack.ps1` wrapper). The script:

- unpacks the zip into `solutions/<solution-name>/` with SolutionPackager,
- commits it to a `feature/<solution-name>` branch and pushes it,
- opens a pull request into `develop`.

The script output streams into the page as it runs, so you can follow each step. When it finishes, the page shows the branch used and links straight to the unpacked folder in Solution Explorer.

### 3. Browsing and comparing

**Solution Explorer** reads the `solutions/` folder of the Power Platform ALM repo. You can open any component file and see a structured summary, readable tables and a tidied-up raw preview of the XML, and compare the same file across two versions of a solution (for example `V1DemoofApp` against `V3DemoofApp`).

### 4. Importing back into an environment

From Solution Explorer, **Import** opens a dialog where you pick the target environment. The app then:

1. runs `Pack-Solution.ps1` to rebuild the solution zip from the folder,
2. imports it through the Dataverse Web API (`ImportSolution`),
3. records the import in the audit database (who, what, where and when),
4. polls the import job every 30 seconds and updates the audit record with the final status.

## Tech stack

- .NET 8, Blazor Web App (interactive server rendering)
- [MudBlazor](https://mudblazor.com/) for the UI
- Microsoft Entra ID sign-in with Microsoft.Identity.Web
- Dataverse Web API, authenticated with Azure.Identity (`ClientSecretCredential`)
- Entity Framework Core 8 with SQL Server for the audit trail
- PowerShell scripts for unpacking and packing (from the Power Platform ALM repo)

## Project structure

```text
dynamics-workbench/
|-- Dynamics365Workbench.sln
|-- tests/Dynamics365Workbench.Tests/   NUnit tests for the services
`-- src/Dynamics365Workbench/
    |-- Automation/        Invoke-AlmUnpack.ps1, the wrapper that runs Unpack-And-Push.ps1
    |-- Components/
    |   |-- Pages/         Home, Tenant Solutions, Solution Explorer
    |   |-- Dialogs/       Solution import dialog
    |   `-- Layout/        App shell and navigation
    |-- Data/              AuditDbContext and EF Core migrations
    |-- Models/            Options classes and records
    |-- Services/          One folder per service, each behind an interface
    |-- wwwroot/           CSS and images
    |-- Program.cs         Dependency injection, authentication and the export endpoint
    `-- appsettings.json   Settings, with every secret left blank
```

## Services

Each service sits behind an interface and is registered in `Program.cs`, so the pages only depend on interfaces.

| Service | What it does |
|---|---|
| `PowerPlatformSolutionService` | Calls the Dataverse Web API: list, export and import solutions, and check import job status |
| `AlmAutomationService` | Saves an uploaded zip and runs the unpack script, streaming its output line by line |
| `SolutionPackService` | Runs `Pack-Solution.ps1` to rebuild a solution zip from a folder |
| `SolutionExplorerService` | Reads solution folders, previews files and compares files across versions |
| `SolutionExplorerStateService` | Holds the Solution Explorer page state (current folder, comparison, pack result) |
| `SolutionExplorerNavigationService` | Builds links into Solution Explorer |
| `TenantSolutionsStateService` | Holds the Tenant Solutions page state (search, connection status, export links) |
| `ExportSolutionStateService` | Holds the Home page upload state (selected file, live log, result) |
| `ConfigurationValidationService` | Checks the ALM repo path and unpack script exist before an upload starts |
| `LogLineProcessingService` | Classifies script output lines (success, warning, error) and formats links |
| `FileAndFormatService` | Small helpers for zip file checks and file sizes |
| `AuditService` | Writes and updates import records in the audit database |

## Audit database

Every solution import is recorded in a SQL Server database through Entity Framework Core (`Data/AuditDbContext.cs`). The database has one table, `SolutionImportAudits`. Each row links to three things that live **outside** the database, so these links are stored as values rather than foreign keys:

- the **signed-in user** from Entra ID (`UserId`),
- the **target environment** chosen from `PowerPlatform:Environments` (`EnvironmentName`, `EnvironmentUrl`),
- the **Dataverse import job** that does the import (`ImportJobId`), which the app polls for progress.

```mermaid
erDiagram
    SolutionImportAudits {
        int Id PK "identity"
        uniqueidentifier ImportJobId "nullable, Dataverse importjobid"
        nvarchar(256) UserId "required, indexed"
        nvarchar(256) EnvironmentName "required, indexed"
        nvarchar(512) EnvironmentUrl "required"
        nvarchar(256) SolutionName "required"
        datetime2 Timestamp "required, UTC, indexed"
        nvarchar(50) ImportStatus "InProgress, Success or Timeout"
        nvarchar(2000) ErrorMessage "nullable"
    }

    EntraIdUser {
        string preferred_username "stored as UserId"
    }

    ConfiguredEnvironment {
        string Id "from PowerPlatform:Environments"
        string Name "stored as EnvironmentName"
        string Url "stored as EnvironmentUrl"
    }

    DataverseImportJob {
        guid importjobid "stored as ImportJobId"
        int progress "polled every 30 seconds"
    }

    EntraIdUser ||..o{ SolutionImportAudits : "starts"
    ConfiguredEnvironment ||..o{ SolutionImportAudits : "is the target of"
    SolutionImportAudits |o..o| DataverseImportJob : "tracks"
```

Dotted lines mean the link is by value only, with no foreign key in the database.

**How a row changes during an import**

1. The row is created with `ImportStatus = InProgress` as soon as Dataverse accepts the import and returns an import job ID.
2. The app checks the import job's progress every 30 seconds.
3. At 100% the row is updated to `Success`. If the job hasn't finished after 120 checks (60 minutes), it's updated to `Timeout` with an error message.

`UserId`, `EnvironmentName` and `Timestamp` are indexed, so the audit trail can be filtered by who, where and when.

## Setup

### Prerequisites

- Windows (the PowerShell scripts and SolutionPackager only run on Windows)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server Express, or any SQL Server you can point the connection string at
- A clone of [Power Platform ALM](https://github.com/messat/power-platform-alm), set up as described in its README
- A Microsoft Entra ID tenant with at least one Dataverse environment
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), signed in with `az login`. The unpack script uses it to open the pull request after each upload

### 1. Clone the repo

```powershell
git clone https://github.com/messat/dynamics-workbench.git
cd dynamics-workbench
```

### 2. Create the app registrations in Entra ID

The app uses two sets of credentials. They can be the same app registration or two separate ones.

| Purpose | Settings section | What it needs |
|---|---|---|
| Signing users in to the app | `AzureAd` | A **Web** redirect URI of `https://localhost:7227/signin-oidc` and a client secret |
| Calling Dataverse | `PowerPlatform` | A client secret, plus an **Application User** for the app registration in each Dataverse environment, with a security role that can read, export and import solutions |

### 3. Store your settings with user-secrets

`appsettings.json` has every tenant ID, client ID, secret and environment URL left blank. Locally, the real values go in .NET user-secrets, which are stored outside the repo and loaded automatically in Development:

```powershell
$project = ".\src\Dynamics365Workbench\Dynamics365Workbench.csproj"

dotnet user-secrets set "AzureAd:TenantId" "<tenant-id>" --project $project
dotnet user-secrets set "AzureAd:ClientId" "<sign-in-app-client-id>" --project $project
dotnet user-secrets set "AzureAd:ClientSecret" "<sign-in-app-secret>" --project $project

dotnet user-secrets set "PowerPlatform:TenantId" "<tenant-id>" --project $project
dotnet user-secrets set "PowerPlatform:ClientId" "<dataverse-app-client-id>" --project $project
dotnet user-secrets set "PowerPlatform:ClientSecret" "<dataverse-app-secret>" --project $project
dotnet user-secrets set "PowerPlatform:EnvironmentUrl" "https://<org>.crm.dynamics.com" --project $project
dotnet user-secrets set "PowerPlatform:Environments:0:Url" "https://<org>.crm.dynamics.com" --project $project
dotnet user-secrets set "PowerPlatform:Environments:1:Url" "https://<second-org>.crm.dynamics.com" --project $project

dotnet user-secrets set "AlmAutomation:RepositoryRoot" "C:\path\to\power-platform-alm" --project $project
```

`PowerPlatform:Environments` is the list of target environments offered in the import dialog. `appsettings.json` already names them "Sandbox 1" and "Sandbox 2"; set `Id` and `Name` too if you want different ones.

### 4. Create the audit database

The connection string in `appsettings.json` points at `.\SQLEXPRESS` with Windows authentication. Create the database from the migrations:

```powershell
dotnet tool install --global dotnet-ef --version 8.*
dotnet ef database update --project .\src\Dynamics365Workbench
```

### 5. Run the app

```powershell
dotnet run --project .\src\Dynamics365Workbench --launch-profile https
```

Then open `https://localhost:7227` and sign in.

## Tests

The `tests/Dynamics365Workbench.Tests` project has 121 NUnit tests covering every service. They don't need a tenant, a Dataverse environment, Azure DevOps or SQL Server, so they run on any Windows machine with the .NET 8 SDK:

```powershell
dotnet test
```

| Area | What's tested | How |
|---|---|---|
| `LogLineProcessingService` | Success and error classification of script output, link formatting, and that script output can't inject HTML into the page | Plain unit tests |
| `FileAndFormatService`, `ExportSolutionStateService` | Zip checks, file sizes, and the upload state from start to complete or failed | Plain unit tests |
| `TenantSolutionsStateService` | Search, managed count, export links and masking of tenant and client IDs | NSubstitute fake of the Dataverse service |
| `SolutionExplorerService` | Folder listing, file previews, version compare, and blocking `..\` paths outside the solutions folder | A small fake ALM repo in a temp folder |
| `ConfigurationValidationService`, `SolutionExplorerNavigationService` | Configuration messages and Solution Explorer links | Temp folders and NSubstitute |
| `PowerPlatformSolutionService` | Missing-setting checks, which stop a call before it reaches Dataverse | NSubstitute, no network |
| `AuditService` | Logging an import and updating its status to Success or Timeout | EF Core in-memory database |
| `AlmAutomationService`, `SolutionPackService` | Saving the upload, running the script, streaming its output and reading the result | The real `Invoke-AlmUnpack.ps1` wrapper with stub unpack and pack scripts, run through `powershell.exe` (Windows only) |

## Configuration reference

| Setting | Where it goes | Purpose |
|---|---|---|
| `AzureAd:TenantId`, `ClientId`, `ClientSecret` | user-secrets | Entra ID sign-in |
| `PowerPlatform:TenantId`, `ClientId`, `ClientSecret` | user-secrets | Dataverse Web API access |
| `PowerPlatform:EnvironmentUrl` | user-secrets | Default environment for Tenant Solutions |
| `PowerPlatform:Environments` | user-secrets (URLs), `appsettings.json` (names) | Import targets |
| `AlmAutomation:RepositoryRoot` | user-secrets | Path to your Power Platform ALM clone |
| `AlmAutomation:UnpackScriptPath`, `PackScriptPath` | `appsettings.json` | Script paths, relative to the ALM repo root |
| `AlmAutomation:UploadsRoot` | `appsettings.json` | Where uploaded zips are saved (`App_Data\Uploads`, git-ignored) |
| `AlmAutomation:PowerShellExecutable` | `appsettings.json` | PowerShell used to run the scripts (`powershell.exe`) |
| `AlmAutomation:MaxUploadSizeMb` | `appsettings.json` | Upload size limit (100 MB) |
| `ConnectionStrings:AuditDb` | `appsettings.json` | Audit database |

## Known limitations

- **Unpacked Solutions view.** The "Import Solutions" menu item opens an Unpacked Solutions view of `App_Data\Unpacked`. This was an early feature for unpacking straight into the app, and it was never finished, so the view is empty. Importing works from the main Solution Explorer.
- **Azure DevOps pull requests.** Uploads always ask the unpack script to open a pull request, and that step only works when the Power Platform ALM repo's remote is in Azure DevOps. With any other remote the push succeeds but the upload is reported as failed.
- **Windows only.** The app runs the PowerShell scripts with `powershell.exe`, and SolutionPackager is a .NET Framework tool.
- **Local development setup.** Settings are kept in user-secrets for local use. The app hasn't been set up for hosting, which would need a secret store such as Azure Key Vault.
