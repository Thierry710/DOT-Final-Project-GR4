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
| `TwoFactorEnabled` | `bool` | Default `false`. Set `true` only once the user verifies their first TOTP code — a non-null `TwoFactorSecret` alone means enrolment started, not that 2FA is required at login |
| `MustChangePassword` | `bool` | Default `false`. Set `true` when an admin creates the account or resets its password; cleared the next time the holder changes their own password. Enforced server-side by a global action filter (every endpoint except `change-password` and `me` returns `403` while this is `true`), and surfaced to the client as a `pwd_change` JWT claim |
| `FailedLoginAttempts` | `int` | Default `0` (CLR default, not a DB default) |
| `LockoutEnd` | `DateTime?` | `datetime` |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Navigation collections: `Batches` (as producer), `QualityChecks` (as
inspector), `WarehouseStorages` (as operator), `AuditLogs`, `Orders` (as
client), `StageEvents`, `UploadedDocuments`, `RefreshTokens`.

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
| `OrderId` | `int` | FK → `Order`, **required** — every batch must belong to an order |
| `Status` | `BatchStatus` | Stored as string, max 20; DB default `'Harvested'` |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationships: `Producer` (`User`, required), `Order` (required). One-to-one:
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
| `Grade` | `string?` | Max 10. Cupping/export grade, e.g. `"AA"`, `"A"`, `"B"` |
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
| `Location` | `string` | Required, max 100. (Renamed from `StorageLocation`.) |
| `StoredAt` | `DateTime` | `datetime`, DB default `GETDATE()`. (Renamed from `ArrivalTime`.) |
| `DispatchedAt` | `DateTime?` | `datetime` |

There is no `Status` field: it was removed because it duplicated `Batch.Status`
and could drift out of sync with it. Whether a batch is currently in storage
or has been dispatched is read off `Batch.Status` (`Stored` vs. later stages)
instead. The `StorageStatus` enum was removed along with it.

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

### RefreshToken

| Field | Type | Notes |
|---|---|---|
| `TokenId` | `int` | Primary key (explicit `HasKey`, since the name doesn't match EF's key-discovery convention) |
| `UserId` | `int` | FK → `User` |
| `TokenHash` | `string` | Required, max 200 |
| `ExpiresAt` | `DateTime` | `datetime` |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |
| `RevokedAt` | `DateTime?` | `datetime`, nullable |

Relationship: `User` (required, many RefreshTokens → one User).

### MfaChallenge

A short-lived, single-use ticket issued by `POST /api/auth/login` when the
account has two-factor on, redeemed by `POST /api/auth/login/2fa`. Mirrors
`RefreshToken`'s hashed-token shape rather than being a second JWT type.

| Field | Type | Notes |
|---|---|---|
| `ChallengeId` | `int` | Primary key |
| `UserId` | `int` | FK → `User` |
| `TokenHash` | `string` | Required, max 200 |
| `ExpiresAt` | `DateTime` | `datetime`, 5 minutes after creation |
| `CreatedAt` | `DateTime` | `datetime`, DB default `GETDATE()` |

Relationship: `User` (required, `DeleteBehavior.Restrict`). Indexed on `UserId`.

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
- **`CoffeeVariety`**: `Bourbon`, `Caturra`, `Catuai`, `Typica`, `Arabica`, `Robusta`, `Other`
- **`OrderStatus`**: `Open`, `Fulfilling`, `Completed`, `Cancelled`
- **`ProcessingMethod`**: `Wet`, `Dry`
- **`DocType`**: `Certification`, `QualityCertificate`, `QualityReport`, `ExportPermit`, `Invoice`, `BillOfLading`, `PackingList`, `Photo`, `Other`

`StorageStatus` no longer exists — it was removed along with `WarehouseStorage.Status` (see the `WarehouseStorage` entity above).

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

`BatchRules` defines `MinMoisturePercent` (`9.0`) and `MaxMoisturePercent`
(`12.5`) as the acceptable moisture range for the `Processed → InTransit`
step. As of this writing, `BatchWorkflow.CanMove` does not itself check
`ProcessingRecord.MoisturePercent` against these constants — they exist as
the named values to use for that gate, not yet as an enforced check.

## Append-only entities

**`StageEvent`** and **`AuditLog`** are append-only: nothing in this codebase
exposes an Update or Delete operation for either entity, by convention. On
top of that, `AppDbContext` overrides `SaveChanges`/`SaveChangesAsync` to
enforce it directly: before delegating to the base implementation, it walks
`ChangeTracker.Entries()` and throws an `InvalidOperationException` (naming
the entity type and whether the blocked operation was an update or a delete)
if it finds any `StageEvent` or `AuditLog` entry in `EntityState.Modified` or
`EntityState.Deleted`. Both entities are meant to be a permanent, growing
history — of a batch's status changes (`StageEvent`) and of actions taken in
the system (`AuditLog`) — rather than records that get edited in place.

---

API endpoints are not yet documented here — see Swagger (`/swagger`) once
`TraceLinq.Api` controllers exist.
