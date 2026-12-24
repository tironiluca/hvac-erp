namespace HvacErp.Application.Dtos;

/// <summary>From when on something is behind, for what needs attention.</summary>
/// <param name="IdleQuoteDays">Days without news after which an open quote counts.</param>
/// <param name="QuoteDays">The age in days past which an open quote counts no more.</param>
/// <param name="AppointmentDays">How many days back an installation or a visit without a result still counts.</param>
/// <param name="StalledExportHours">Hours after which an order still waiting for the ERP counts.</param>
public record AttentionLimitsDto(int IdleQuoteDays, int QuoteDays, int AppointmentDays, int StalledExportHours);
