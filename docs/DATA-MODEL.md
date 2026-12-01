# TraceLinq Data Model

TraceLinq is a coffee export traceability system: it tracks a coffee batch from
harvest on a producer's farm through processing, transit, inspection, storage,
and export, and ties batches to client orders and supporting documents along
the way.

**This document reflects the current state of the code in `TraceLinq.Data`**
(`Models/`, `AppDbContext.cs`, `BatchWorkflow.cs`) as of this writing. It is a
description of what is implemented, not a design proposal — if the code
changes, this doc is out of date until it's refreshed.

## Entities

Unless noted otherwise, all foreign keys use `DeleteBehavior.Restrict` (no
cascade deletes).

### User

| Field | Type | Notes |
|---|---|---|
| `UserId` | `int` | Primary key |
| `Username` | `string` | Required, max 50, unique index |
| `PasswordHash` | `string` | Required, max 200 |
| `FullName` | `string` | Required, max 100 |
| `Role` | `UserRole` | Stored as string, max 20 |
| `IsActive` | `bool` | Default `true`; DB default `1`, `ValueGeneratedNever()` so an explicit `false` is always sent |
| `TwoFactorSecret` | `string?` | Max 500. Encrypted at rest by the application before being persisted (comment in code; not an EF-level concern) |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Navigation collections: `Batches` (as producer), `QualityChecks` (as
inspector), `WarehouseStorages` (as operator), `AuditLogs`, `Orders` (as
client), `StageEvents`, `UploadedDocuments`.

### Order

| Field | Type | Notes |
|---|---|---|
| `OrderId` | `int` | Primary key |
| `ClientId` | `int` | FK → `User` |
| `Variety` | `CoffeeVariety` | Stored as string, max 20 |
| `Quantity` | `decimal` | `[Range(0.01, 9999999999999999.99)]`; column `decimal(18,2)` |
| `Unit` | `string` | Required, max 20 |
| `RequestedDate` | `DateOnly` | Column type `date` |
| `Status` | `OrderStatus` | Stored as string, max 20; DB default `'Open'` |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationships: `Client` (`User`, many Orders → one User). Navigation
collections: `Batches`, `Documents`.

### Batch

| Field | Type | Notes |
|---|---|---|
| `BatchId` | `string` | Primary key, max 30. Generated in code (e.g. `BT-yyyyMMdd-NNN`), **not** database-generated (`ValueGeneratedNever()`) |
| `Variety` | `CoffeeVariety` | Stored as string, max 20 |
| `Quantity` | `decimal` | `[Range(0.01, 9999999999999999.99)]`; column `decimal(18,2)` |
| `Unit` | `string` | Required, max 20 |
| `OriginLocation` | `string` | Required, max 150 |
| `HarvestDate` | `DateOnly` | Column type `date` |
| `ProducerId` | `int` | FK → `User` |
| `OrderId` | `int?` | FK → `Order`, nullable |
| `Status` | `BatchStatus` | Stored as string, max 20; DB default `'Harvested'` |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationships: `Producer` (`User`, required), `Order` (nullable). One-to-one:
`QualityCheck?`, `WarehouseStorage?`, `ProcessingRecord?`. Navigation
collections: `StageEvents`, `Documents`.

### ProcessingRecord

One-to-one with `Batch` (unique index on `BatchId`).

| Field | Type | Notes |
|---|---|---|
| `ProcessingRecordId` | `int` | Primary key |
| `BatchId` | `string` | Required, max 30. FK → `Batch`, unique |
| `Method` | `ProcessingMethod` | Stored as string, max 10 |
| `StartDate` | `DateOnly` | Column type `date` |
| `EndDate` | `DateOnly?` | Column type `date` |
| `OutputWeight` | `decimal?` | Column `decimal(18,2)` |
| `MoisturePercent` | `decimal?` | Column `decimal(5,2)` |
| `Facility` | `string` | Required, max 150 |

Relationship: `Batch` (required, one-to-one).

### QualityCheck

One-to-one with `Batch` (unique index on `BatchId`).

| Field | Type | Notes |
|---|---|---|
| `CheckId` | `int` | Primary key |
| `BatchId` | `string` | Required, max 30. FK → `Batch`, unique |
| `InspectorId` | `int` | FK → `User` |
| `Result` | `QualityResult` | Stored as string, max 10 |
| `Remarks` | `string?` | Max 300 |
| `CheckedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationships: `Batch` (required, one-to-one), `Inspector` (`User`, required).

### WarehouseStorage

Table name `WarehouseStorage`. One-to-one with `Batch` (unique index on
`BatchId`).

| Field | Type | Notes |
|---|---|---|
| `StorageId` | `int` | Primary key |
| `BatchId` | `string` | Required, max 30. FK → `Batch`, unique |
| `OperatorId` | `int` | FK → `User` |
| `StorageLocation` | `string` | Required, max 100 |
| `ArrivalTime` | `DateTime` | `datetime`, DB default `GETDATE()` |
| `Status` | `StorageStatus` | Stored as string, max 20; DB default `'In Storage'`. Uses an explicit `ValueConverter` because the DB stores `"In Storage"` with a space, which doesn't match the enum member name `InStorage` |
| `DispatchedAt` | `DateTime?` | `datetime` |

Relationships: `Batch` (required, one-to-one), `Operator` (`User`, required).

### StageEvent

| Field | Type | Notes |
|---|---|---|
| `StageEventId` | `int` | Primary key |
| `BatchId` | `string` | Required, max 30. FK → `Batch` |
| `Status` | `BatchStatus` | Stored as string, max 20 |
| `OccurredAt` | `DateTime` | `datetime`, DB default `GETDATE()` |
| `UserId` | `int` | FK → `User` |
| `Notes` | `string?` | Max 300 |

Relationships: `Batch` (required, many StageEvents → one Batch), `User`
(required, many StageEvents → one User).

### Document

| Field | Type | Notes |
|---|---|---|
| `DocumentId` | `int` | Primary key |
| `BatchId` | `string?` | Max 30. FK → `Batch`, nullable |
| `OrderId` | `int?` | FK → `Order`, nullable |
| `DocType` | `DocType` | Stored as string, max 30 |
| `FileRef` | `string` | Required, max 300 |
| `IsClientVisible` | `bool` | |
| `UploadedByUserId` | `int` | FK → `User` |
| `UploadedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |
| `Stage` | `BatchStatus?` | Stored as string, max 20. Which point in the batch's lifecycle this document belongs to, if applicable |

Relationships: `Batch` (nullable), `Order` (nullable), `UploadedBy` (`User`,
required).

### AuditLog

Table name `AuditLog` (singular).

| Field | Type | Notes |
|---|---|---|
| `LogId` | `int` | Primary key |
| `UserId` | `int?` | FK → `User`, nullable |
| `Action` | `string` | Required, max 200 |
| `BatchId` | `string?` | Max 30. **Not** a foreign key — intentionally a plain reference, not a navigation |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationship: `User` (nullable).

### Location

| Field | Type | Notes |
|---|---|---|
| `LocationId` | `int` | Primary key |
| `LocationName` | `string` | Required, max 100, unique index |

No relationships to other entities in the current model.

## Enums

- **`UserRole`**: `Admin`, `Producer`, `Inspector`, `Warehouse`, `Client`
- **`BatchStatus`** (see next section for ordering and transitions): `Harvested`, `Processed`, `InTransit`, `Received`, `Sorting`, `Passed`, `Failed`, `Packed`, `Stored`, `Exported`, `Delivered`
- **`QualityResult`**: `Passed`, `Failed`
- **`StorageStatus`**: `InStorage`, `Dispatched`
- **`CoffeeVariety`**: `Bourbon`, `Caturra`, `Catuai`, `Typica`, `Arabica`, `Robusta`, `Other`
- **`OrderStatus`**: `Open`, `Fulfilling`, `Completed`, `Cancelled`
- **`ProcessingMethod`**: `Wet`, `Dry`
- **`DocType`**: `QualityCertificate`, `ExportPermit`, `Invoice`, `PackingList`, `Photo`, `Other`

## Batch status workflow

`BatchStatus` values, in declaration order:

```
Harvested, Processed, InTransit, Received, Sorting, Passed, Failed, Packed, Stored, Exported, Delivered
```

The legal transitions are whatever `BatchWorkflow.CanMove(from, to)` actually
checks — there is no other enforcement layer:

| From | Allowed `to` |
|---|---|
| `Harvested` | `Processed` |
| `Processed` | `InTransit` |
| `InTransit` | `Received` |
| `Received` | `Sorting` |
| `Sorting` | `Passed` or `Failed` |
| `Passed` | `Packed` |
| `Packed` | `Stored` |
| `Stored` | `Exported` |
| `Exported` | `Delivered` |
| `Failed` | none (terminal) |
| `Delivered` | none (terminal) |

So the shape is a straight chain from `Harvested` through `Sorting`, which
then branches: either into `Failed` (a dead end), or into
`Passed → Packed → Stored → Exported → Delivered`.

`BatchWorkflow.CanStore(status)` is a separate, narrower check: it returns
`true` only when `status == BatchStatus.Packed` — i.e. only a batch that has
been packed is allowed into warehouse storage.

## Append-only entities

By convention, **`StageEvent`** and **`AuditLog`** are append-only: nothing in
this codebase exposes an Update or Delete operation for either entity (this is
enforced by convention/code review, not by a database constraint or EF Core
configuration). Both are meant to be a permanent, growing history — of a
batch's status changes (`StageEvent`) and of actions taken in the system
(`AuditLog`) — rather than records that get edited in place.

---

API endpoints are not yet documented here — see Swagger (`/swagger`) once
`TraceLinq.Api` controllers exist.
