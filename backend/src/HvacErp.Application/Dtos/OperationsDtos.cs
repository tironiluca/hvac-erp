using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>How the work goes in a period.</summary>
/// <param name="Repairs">One row for each type, always.</param>
/// <param name="Crews">By number, the installers without one last. Only those still working.</param>
public record OperationsDto(DateOnly From, DateOnly To, LeadTimeDto Installations, List<RepairTurnaroundDto> Repairs, JobResultsDto Jobs,
    List<CrewUseDto> Crews);

/// <summary>How much of a crew's time went to jobs, in half-days of each of its installers.</summary>
/// <param name="Crew">Its number; null for the installers without a crew.</param>
/// <param name="StoreId">The store it works for; null for every store.</param>
/// <param name="Installers">How many they are.</param>
/// <param name="AvailableHalfDays">Mondays to Fridays, without closed days, their leave and time reserved without a job.</param>
/// <param name="BookedHalfDays">Those of them with an installation or a repair visit, in any store, unless it was not done.</param>
/// <param name="ExtraHalfDays">Half-days worked beside the available ones: on a weekend, a closed day or leave.</param>
public record CrewUseDto(int? Crew, int? StoreId, string? StoreName, int Installers, int AvailableHalfDays, int BookedHalfDays, int ExtraHalfDays);

/// <summary>From the client's yes to the installation, for the quotes whose first installation day falls in the period.</summary>
/// <param name="MedianDays">Half of them waited at most this many days from the first confirmation; null without any.</param>
/// <param name="Within30Days">Those that waited at most 30 days.</param>
public record LeadTimeDto(int Count, double? MedianDays, int Within30Days);

/// <summary>Repairs or revisions opened and closed in the period.</summary>
/// <param name="OpenedCount">Those entered in it, closed or not.</param>
/// <param name="ClosedCount">Those closed in it and not reopened since, whenever they were entered.</param>
/// <param name="MedianDays">Half of the closed ones took at most this many days from being entered; null without any.</param>
/// <param name="Within7Days">Closed ones that took at most 7 days.</param>
public record RepairTurnaroundDto(RepairType Type, int OpenedCount, int ClosedCount, double? MedianDays, int Within7Days);

/// <summary>Installations and repair visits whose last day falls in the period, by how they went.</summary>
/// <param name="Open">Those nobody gave a result, still to come ones included.</param>
public record JobResultsDto(int Done, int NotDone, int Open);
