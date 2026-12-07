# TraceLinq – System Architecture

TraceLinq is a supply-chain traceability system. A producer registers a batch, an inspector passes or fails it, the warehouse receives and dispatches it, and anyone can look up its history by scanning the batch QR code.

Diagrams use [Mermaid](https://mermaid.js.org/) and render on GitHub and in VS Code.

## 1. Solution layout

| Project | Role |
|---|---|
| `TraceLinq` | ASP.NET Core Razor Pages web app (UI, auth, page models). |
| `TraceLinq.Data` | EF Core data library: `AppDbContext`, models, migrations, business rules, password hashing, dev seeder. |
| `TraceLinq.Tests` | xUnit tests for `BatchIdGenerator` and `BatchRules`. |
| `TraceLinq.Api` | Empty scaffold. Not used. |

Stack: .NET 10, Razor Pages, EF Core, SQL Server (LocalDB in development), Bootstrap, QRCoder.

## 2. Context and containers

```mermaid
flowchart LR
    subgraph Users
        P[Producer]
        I[Inspector]
        W[Warehouse operator]
        A[Admin]
        V[Public visitor<br/>scans QR]
    end

    subgraph App["TraceLinq (ASP.NET Core Razor Pages)"]
        UI[Razor Pages<br/>Admin / Producer / Inspector / Warehouse / Trace / Account]
        AUTH[Cookie auth +<br/>role policies]
        LOGIC[TraceLinq.Data<br/>BatchRules, BatchWorkflow,<br/>BatchIdGenerator, PasswordHasher]
        EF[AppDbContext<br/>EF Core]
        QR[QrCodeHelper<br/>QRCoder PNG]
    end

    DB[(SQL Server<br/>SupplyChainDB)]

    P & I & W & A --> UI
    V -->|/Trace| UI
    UI --> AUTH
    UI --> LOGIC
    UI --> QR
    LOGIC --> EF
    UI --> EF
    EF --> DB
```

The app is a single deployable monolith. Page models call the business rules in `TraceLinq.Data` directly and use `AppDbContext` through dependency injection. There is no separate API tier in use.

## 3. Request pipeline

Configured in `TraceLinq/Program.cs`:

```mermaid
flowchart LR
    R[Request] --> H[HTTPS redirect]
    H --> RT[Routing]
    RT --> AN[Authentication<br/>cookie]
    AN --> AZ[Authorization<br/>folder policies]
    AZ --> RP[Razor Page handler]
    RP --> DB[(DB)]
```

On startup the app runs `db.Database.Migrate()`. In Development only it also runs `DbSeeder.Seed` (sample users, locations, one batch). Outside Development it enables the exception handler and HSTS.

## 4. Pages and access

```mermaid
flowchart TB
    subgraph Public
        Index[/Index/]
        Login[/Account/Login/]
        Trace[/Trace?BatchId=.../]
    end
    subgraph Admin
        AD[Dashboard]
        AU[Users: CRUD]
    end
    subgraph Producer
        PD[Dashboard]
        PR[Register]
        PDt[Details + QR label]
    end
    subgraph Inspector
        ID[Dashboard]
        II[Index]
        IC[Check]
        IH[History]
    end
    subgraph Warehouse
        WD[Dashboard: Receive / Dispatch]
    end
```

Each role folder is protected by a policy (`AdminOnly`, `ProducerOnly`, `InspectorOnly`, `WarehouseOnly`). Every other page requires login unless explicitly allowed anonymous.

## 5. Batch lifecycle

```mermaid
stateDiagram-v2
    [*] --> Registered: Producer registers batch
    Registered --> Passed: Inspector passes
    Registered --> Failed: Inspector fails (remarks required)
    Passed --> InStorage: Warehouse receives (picks location)
    InStorage --> Dispatched: Warehouse dispatches
    Failed --> [*]
    Dispatched --> [*]
```

`BatchWorkflow.CanMove` enforces Registered → Passed/Failed and Passed → InStorage. The Dispatch step is applied in the Warehouse page handler and checks `StorageStatus` and `BatchStatus.InStorage` itself rather than going through `CanMove`.

## 6. Data model

```mermaid
erDiagram
    USER ||--o{ BATCH : produces
    USER ||--o{ QUALITYCHECK : inspects
    USER ||--o{ WAREHOUSESTORAGE : operates
    USER ||--o{ AUDITLOG : performs
    BATCH ||--o| QUALITYCHECK : "has at most one"
    BATCH ||--o| WAREHOUSESTORAGE : "has at most one"
    BATCH }o..o{ AUDITLOG : "referenced by BatchId (no FK)"

    USER {
        int UserId PK
        string Username UK
        string PasswordHash
        string FullName
        string Role
        bool IsActive
        datetime CreatedAt
    }
    BATCH {
        string BatchId PK "BT-yyyyMMdd-NNN"
        string ProductType
        decimal Quantity "18,2"
        string Unit
        string OriginLocation
        date ProductionDate
        int ProducerId FK
        string Status
        datetime CreatedAt
    }
    QUALITYCHECK {
        int CheckId PK
        string BatchId FK,UK
        int InspectorId FK
        string Result
        string Remarks
        datetime CheckedAt
    }
    WAREHOUSESTORAGE {
        int StorageId PK
        string BatchId FK,UK
        int OperatorId FK
        string StorageLocation
        datetime ArrivalTime
        string Status
        datetime DispatchedAt
    }
    LOCATION {
        int LocationId PK
        string LocationName UK
    }
    AUDITLOG {
        int LogId PK
        int UserId FK
        string Action
        string BatchId "plain column"
        datetime CreatedAt
    }
```

Notes:
- Enums are stored as strings. `InStorage` is stored as `"In Storage"` (value converters in `AppDbContext`).
- All foreign keys use `DeleteBehavior.Restrict`, so users with history cannot be deleted. They are deactivated instead.
- `Location` is a lookup list used by the Warehouse receive form. `WarehouseStorage.StorageLocation` stores the name as text, not a foreign key.

## 7. Key flows

### Register a batch

```mermaid
sequenceDiagram
    actor Producer
    participant Page as Producer/Register
    participant Rules as BatchRules
    participant Gen as BatchIdGenerator
    participant DB as SQL Server

    Producer->>Page: POST form
    Page->>Rules: CheckQuantity, CheckProductionDate, IsValidUnit
    Page->>Gen: NextIdAsync(today)
    Gen->>DB: read today's IDs
    Page->>DB: INSERT Batch + AuditLog
    alt duplicate key (another producer won the race)
        DB-->>Page: 2627 / 2601
        Page->>Gen: compute next ID, retry (max 5)
    else saved
        Page-->>Producer: redirect to Details (QR code)
    end
```

### Inspect and store

```mermaid
sequenceDiagram
    actor Inspector
    actor Operator as Warehouse
    participant DB as SQL Server

    Inspector->>DB: QualityCheck + Batch.Status=Passed/Failed + AuditLog (one SaveChanges)
    Note over DB: unique index on QualityCheck.BatchId blocks double inspection
    Operator->>DB: WarehouseStorage + Batch.Status=InStorage + AuditLog
    Note over DB: unique index on WarehouseStorage.BatchId blocks double receipt
    Operator->>DB: Dispatch: Status=Dispatched, DispatchedAt, AuditLog
```

### Public trace

A visitor opens `/Trace?BatchId=...` (the QR code encodes this lookup). The page loads the batch with its producer, quality check, inspector and storage record, read-only (`AsNoTracking`), and shows the history.

## 8. Configuration and operations

- Connection string: `ConnectionStrings:DefaultConnection` in `TraceLinq/appsettings.json`, overridable with the `ConnectionStrings__DefaultConnection` environment variable.
- Migrations are created with `dotnet ef migrations add <Name> --project TraceLinq.Data --startup-project TraceLinq` and applied automatically on startup.
- Sample logins exist only when the environment is Development.

## 9. Known limitations

- No tests exist for the page models or the database layer, only for the pure rules.
- `AuditLog.BatchId` has no foreign key, so log rows can reference batches that no longer exist.
- `TraceLinq.Api` is unused and can be removed or built out later.
