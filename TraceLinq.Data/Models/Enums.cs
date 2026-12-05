namespace TraceLinq.Data.Models;

public enum UserRole { Admin, Producer, Inspector, Warehouse, Client }

// Straight chain Harvested..Sorting, then branch to Passed->Packed->Stored->Exported->Delivered
// or terminal Failed. See BatchWorkflow for the transition rules.
public enum BatchStatus
{
    Harvested,
    Processed,
    InTransit,
    Received,
    Sorting,
    Passed,
    Failed,
    Packed,
    Stored,
    Exported,
    Delivered
}

public enum QualityResult { Passed, Failed }

// Controlled set of coffee varieties exported by producers on this platform.
public enum CoffeeVariety { Bourbon, Caturra, Catuai, Typica, Arabica, Robusta, Other }

public enum OrderStatus { Open, Fulfilling, Completed, Cancelled }

public enum ProcessingMethod { Wet, Dry }

public enum DocType
{
    Certification,
    QualityCertificate,
    QualityReport,
    ExportPermit,
    Invoice,
    BillOfLading,
    PackingList,
    Photo,
    Other
}
