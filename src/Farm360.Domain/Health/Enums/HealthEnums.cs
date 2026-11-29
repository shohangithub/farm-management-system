namespace Farm360.Domain.Health.Enums;

/// <summary>
/// Status of a vaccination event.
/// </summary>
public enum VaccinationStatus
{
    Scheduled = 1,
    Completed = 2,
    Overdue   = 3,
    Cancelled = 4,
    /// <summary>Deliberately not given (with a reason); a repeating task schedules its next one from the skip date.</summary>
    Skipped   = 5,
}

/// <summary>
/// What a protocol step / scheduled health task is: a medicine or vaccine (optionally taken from
/// stock) or a care task with no medicine (potash leg wash, daily health check) that is just marked done.
/// </summary>
public enum HealthTaskKind
{
    Medicine = 1,
    CareTask = 2,
}

/// <summary>
/// How a dose is set: a fixed amount per animal, by body weight (a linear "1 per 150 kg" rule or a
/// weight-band table from the leaflet), or taken from the linked medicine's own dose plan.
/// </summary>
public enum DoseMethod
{
    Fixed        = 0,
    Linear       = 1,
    WeightBands  = 2,
    FromMedicine = 3,
}

/// <summary>How a dose came out for one animal.</summary>
public enum DoseStatus
{
    /// <summary>No dose is set (an unlinked medicine with no amount).</summary>
    NotSet     = 0,
    /// <summary>The same amount for every animal.</summary>
    Fixed      = 1,
    /// <summary>Worked out from the animal's weight.</summary>
    ByWeight   = 2,
    /// <summary>The dose depends on weight but the animal has none: weigh it or enter the dose by hand.</summary>
    NoWeight   = 3,
    /// <summary>The weight is outside every band of the dose table: enter the dose by hand.</summary>
    OutOfRange = 4,
}

/// <summary>How a weight-based dose is rounded: not at all (2 decimals), up to the next half, or up to a whole unit.</summary>
public enum DoseRounding
{
    None  = 0,
    Half  = 1,
    Whole = 2,
}

/// <summary>
/// Status of a medical treatment record.
/// </summary>
public enum TreatmentStatus
{
    Ongoing   = 1,
    Completed = 2,
    Failed    = 3,
    Referred  = 4,
}

/// <summary>
/// Severity level of a disease incident/outbreak.
/// </summary>
public enum IncidentSeverity
{
    Mild     = 1,
    Moderate = 2,
    Severe   = 3,
    Critical = 4,
}

/// <summary>
/// Status of a disease incident tracking.
/// </summary>
public enum IncidentStatus
{
    Reported       = 1,
    UnderTreatment = 2,
    Contained      = 3,
    Resolved       = 4,
}

/// <summary>
/// Type of veterinary visit.
/// </summary>
public enum VetVisitType
{
    RoutineCheckup   = 1,
    Emergency        = 2,
    VaccinationDrive = 3,
    Surgery          = 4,
}

/// <summary>
/// Cause of death for a mortality record.
/// </summary>
public enum CauseOfDeath
{
    Disease       = 1,
    Accident      = 2,
    NaturalCauses = 3,
    Unknown       = 4,
    Slaughter     = 5,
}

/// <summary>
/// Frequency for deworming calendar schedules.
/// </summary>
public enum DewormingFrequency
{
    Monthly    = 1,
    Quarterly  = 2,
    BiAnnual   = 3,
    Annual     = 4,
    Custom     = 5,
}
