using System;
using System.Globalization;
using Farm360.Application.Livestock.DTOs;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Domain.Feeding.Enums;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Livestock.Enums;

namespace Farm360.Application.Reporting.Definitions.Feeding;

/// <summary>
/// Plain-language wording shared by the feeding and inventory reports: enum values a farmer would
/// not recognise ("CattleBeef", "LowStock") turned into words, in both report languages, and dates
/// and periods written the way people say them.
/// </summary>
internal static class FeedReportText
{
    public static LocalizedText NotRecorded { get; } = new("Not recorded", "রেকর্ড নেই");

    public static LocalizedText Species(AnimalSpecies species) => species switch
    {
        AnimalSpecies.CattleBeef => new LocalizedText("Beef cattle", "মাংসের গরু"),
        AnimalSpecies.CattleDairy => new LocalizedText("Dairy cattle", "দুগ্ধ গাভী"),
        AnimalSpecies.Goat => new LocalizedText("Goat", "ছাগল"),
        AnimalSpecies.Sheep => new LocalizedText("Sheep", "ভেড়া"),
        _ => new LocalizedText("Livestock", "গবাদিপশু"),
    };

    /// <summary>For DTOs that carry the species as its enum name ("CattleBeef").</summary>
    public static LocalizedText Species(string? species)
    {
        if (string.IsNullOrWhiteSpace(species))
        {
            return NotRecorded;
        }

        return Enum.TryParse<AnimalSpecies>(species, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? Species(parsed)
            : new LocalizedText(species, species);
    }

    public static LocalizedText Sex(AnimalSex sex) => sex switch
    {
        AnimalSex.Male => new LocalizedText("Male", "পুরুষ"),
        AnimalSex.Female => new LocalizedText("Female", "স্ত্রী"),
        _ => NotRecorded,
    };

    public static LocalizedText Status(AnimalStatus status) => status switch
    {
        AnimalStatus.Active => new LocalizedText("On farm", "খামারে আছে"),
        AnimalStatus.Quarantined => new LocalizedText("Quarantined", "আলাদা রাখা (কোয়ারেন্টাইন)"),
        AnimalStatus.Sold => new LocalizedText("Sold", "বিক্রিত"),
        AnimalStatus.Slaughtered => new LocalizedText("Slaughtered", "জবাইকৃত"),
        AnimalStatus.Dead => new LocalizedText("Died", "মৃত"),
        AnimalStatus.Transferred => new LocalizedText("Transferred out", "স্থানান্তরিত"),
        _ => NotRecorded,
    };

    public static LocalizedText FeedingStatus(DailyFeedingEntryStatus status) => status switch
    {
        DailyFeedingEntryStatus.Pending => new LocalizedText("Not yet confirmed", "এখনো নিশ্চিত হয়নি"),
        DailyFeedingEntryStatus.Confirmed => new LocalizedText("Fed (confirmed)", "খাওয়ানো হয়েছে (নিশ্চিত)"),
        DailyFeedingEntryStatus.Adjusted => new LocalizedText("Fed (amount changed)", "খাওয়ানো হয়েছে (পরিমাণ পরিবর্তিত)"),
        DailyFeedingEntryStatus.Skipped => new LocalizedText("Skipped", "বাদ দেওয়া হয়েছে"),
        DailyFeedingEntryStatus.Exception => new LocalizedText("Problem reported", "সমস্যা জানানো হয়েছে"),
        _ => NotRecorded,
    };

    public static LocalizedText ItemCategory(InventoryCategory category) => category switch
    {
        InventoryCategory.Feed => new LocalizedText("Feed", "খাদ্য"),
        InventoryCategory.Medicine => new LocalizedText("Medicine", "ওষুধ"),
        InventoryCategory.Vaccine => new LocalizedText("Vaccine", "টিকা"),
        InventoryCategory.Chemical => new LocalizedText("Chemical", "রাসায়নিক"),
        InventoryCategory.Equipment => new LocalizedText("Equipment", "যন্ত্রপাতি"),
        InventoryCategory.Consumable => new LocalizedText("Consumable supplies", "ব্যবহার্য সামগ্রী"),
        _ => new LocalizedText("Other", "অন্যান্য"),
    };

    public static LocalizedText StockStatus(InventoryStatus status) => status switch
    {
        InventoryStatus.Sufficient => new LocalizedText("OK", "পর্যাপ্ত"),
        InventoryStatus.LowStock => new LocalizedText("Low — reorder", "কম — অর্ডার দিন"),
        InventoryStatus.OutOfStock => new LocalizedText("Out of stock", "মজুদ শেষ"),
        InventoryStatus.Excess => new LocalizedText("More than needed", "প্রয়োজনের বেশি"),
        _ => NotRecorded,
    };

    /// <summary>"B-04", or "B-04 (Sold 12-Nov-2026)" / "B-04 (বিক্রি ১২ নভেম্বর ২০২৬)" once the animal has left the farm.</summary>
    public static string Tag(AnimalDto animal, ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(animal);
        ArgumentNullException.ThrowIfNull(context);
        return AnimalLabels.Tag(animal.TagId, animal.Status, animal.ExitDate ?? animal.SaleDate ?? animal.DeathDate,
            context.Language, context.BengaliNumerals);
    }

    /// <summary>"18 Nov 2026".</summary>
    public static string Day(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>"1 Nov – 18 Nov 2026", or "18 Nov 2026" for a single day.</summary>
    public static string Period(DateRange period)
    {
        if (period.From == period.To)
        {
            return Day(period.From);
        }

        var from = period.From.Year == period.To.Year
            ? period.From.ToString("d MMM", CultureInfo.InvariantCulture)
            : Day(period.From);

        return $"{from} – {Day(period.To)}";
    }

    /// <summary>A month group band: "Month: November 2026".</summary>
    public static LocalizedText Month(DateOnly date)
    {
        var month = date.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        return new LocalizedText($"Month: {month}", $"মাস: {month}");
    }
}
