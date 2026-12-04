namespace TraceLinq.Data;

// Validation rules for batches. Kept here (not in a page or controller) so they
// can be unit tested without a web server or database.
public static class BatchRules
{
    // Units a producer can choose from when registering a batch.
    public static readonly string[] Units = { "kg", "t", "L", "bags", "crates", "pieces" };

    public const decimal MaxQuantity = 1_000_000_000m;

    // Green coffee is export-ready between these moisture levels (percent). Provisional
    // values: to be confirmed with the product owner.
    public const decimal MinMoisturePercent = 9.0m;
    public const decimal MaxMoisturePercent = 12.5m;

    public static bool IsValidUnit(string? unit) => unit != null && Units.Contains(unit);

    // Returns an error message, or null when the quantity is fine.
    public static string? CheckQuantity(decimal? quantity)
    {
        if (quantity is null)
            return "Quantity is required.";
        if (quantity <= 0)
            return "Quantity must be greater than 0.";
        if (quantity > MaxQuantity)
            return "Quantity cannot be more than 1,000,000,000.";
        // The database column is decimal(18,2): more decimals would be silently rounded.
        if (decimal.Round(quantity.Value, 2) != quantity.Value)
            return "Quantity can have at most 2 decimal places.";
        return null;
    }

    // Returns an error message, or null when the date is fine. "today" is passed in
    // so tests do not depend on the real clock.
    public static string? CheckHarvestDate(DateOnly? date, DateOnly today)
    {
        if (date is null)
            return "Harvest date is required.";
        if (date > today)
            return "Harvest date cannot be in the future.";
        return null;
    }

    // Returns an error message, or null when the processing start date is fine.
    public static string? CheckProcessingStart(DateOnly? start, DateOnly harvestDate, DateOnly today)
    {
        if (start is null)
            return "Start date is required.";
        if (start < harvestDate)
            return "Processing cannot start before the harvest date.";
        if (start > today)
            return "Start date cannot be in the future.";
        return null;
    }

    // Returns an error message, or null when the (optional) end date is fine.
    public static string? CheckProcessingEnd(DateOnly? end, DateOnly start, DateOnly today)
    {
        if (end is null)
            return null;
        if (end < start)
            return "End date cannot be before the start date.";
        if (end > today)
            return "End date cannot be in the future.";
        return null;
    }

    // Weight of the processed (green) coffee. Same limits as a batch quantity.
    public static string? CheckOutputWeight(decimal? weight)
    {
        if (weight is null)
            return "Output weight is required.";
        if (weight <= 0)
            return "Output weight must be greater than 0.";
        if (weight > MaxQuantity)
            return "Output weight cannot be more than 1,000,000,000.";
        if (decimal.Round(weight.Value, 2) != weight.Value)
            return "Output weight can have at most 2 decimal places.";
        return null;
    }

    // Moisture is stored as decimal(5,2) and must be a real percentage.
    public static string? CheckMoistureReading(decimal? moisture)
    {
        if (moisture is null)
            return "Moisture percent is required.";
        if (moisture < 0 || moisture > 100)
            return "Moisture percent must be between 0 and 100.";
        if (decimal.Round(moisture.Value, 2) != moisture.Value)
            return "Moisture percent can have at most 2 decimal places.";
        return null;
    }

    // The one rule that stops a batch moving forward on its own: moisture must be in range.
    public static bool IsMoistureInRange(decimal moisture) =>
        moisture >= MinMoisturePercent && moisture <= MaxMoisturePercent;
}
