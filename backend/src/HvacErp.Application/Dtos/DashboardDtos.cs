namespace HvacErp.Application.Dtos;

/// <summary>Everything the home dashboard shows, in one round trip.</summary>
/// <param name="WeekStart">First day of the week the <paramref name="WeekInstallations"/> cover.</param>
/// <param name="Quotes">Where open quotes sit in the sales pipeline.</param>
/// <param name="OpenRepairsByStatus">Open (non-terminal) repairs per status, in lookup order.</param>
/// <param name="UrgentOpenRepairs">Open repairs flagged urgent.</param>
/// <param name="WeekInstallations">Installations scheduled in the 7 days from <paramref name="WeekStart"/>.</param>
/// <param name="RecentActivity">Latest quote / repair status changes, newest first.</param>
/// <param name="ErpExportsFailed">Confirmed orders that did not reach the main ERP and need attention.</param>
/// <param name="FollowUps">The caller's own quote follow-ups due today or overdue.</param>
/// <param name="Today">Everything on today's calendar, and how far it has come.</param>
public record DashboardDto(
    DateTime WeekStart,
    QuotePipelineDto Quotes,
    List<StatusCountDto> OpenRepairsByStatus,
    int UrgentOpenRepairs,
    List<DashboardInstallationDto> WeekInstallations,
    List<ActivityItemDto> RecentActivity,
    int ErpExportsFailed,
    DashboardFollowUpsDto FollowUps,
    DashboardTodayDto Today);

/// <summary>One kind of thing that needs someone to step in.</summary>
/// <param name="Kind"><c>IdleQuotes</c>, <c>OverdueFollowUps</c>, <c>LateInstallations</c>, <c>LateVisits</c>, <c>FailedExports</c> or <c>StalledExports</c>.</param>
/// <param name="Count">How many quotes, installations, repairs or orders there are: what the list filtered by the same kind holds.</param>
/// <param name="Limit">How long the company lets it wait: days for <c>IdleQuotes</c>, hours for <c>StalledExports</c>, null for the others.</param>
public record AttentionDto(string Kind, int Count, int? Limit = null);

/// <summary>Today's appointments of every type, a longer job on each of its days.</summary>
/// <param name="Total">How many there are, without reserved time.</param>
/// <param name="Done">How many of them are done.</param>
/// <param name="NotDone">How many of them were not done.</param>
/// <param name="Items">The first of them and of the reserved time (up to 12): what is still to do first, by time of day, then what is over.</param>
public record DashboardTodayDto(int Total, int Done, int NotDone, List<AppointmentDto> Items);

/// <summary>What the caller has to chase today.</summary>
/// <param name="Overdue">Due before today and not done.</param>
/// <param name="Today">Due today and not done.</param>
/// <param name="Items">The first of them, oldest due day first (up to 8).</param>
public record DashboardFollowUpsDto(int Overdue, int Today, List<DashboardFollowUpDto> Items);

/// <summary>One quote to chase.</summary>
/// <param name="ClientPhone">The client's mobile number, else their phone.</param>
/// <param name="DueDate">The day it is due (date-only).</param>
public record DashboardFollowUpDto(
    int Id,
    int QuoteId,
    string QuoteNumber,
    string ClientName,
    string? ClientPhone,
    DateTime DueDate,
    string? Note);

/// <summary>Quote follow-up counts — each open status is the step the quote is waiting on.</summary>
/// <param name="AwaitingSurvey">Draft quotes: the site survey is next.</param>
/// <param name="AwaitingRecall">Surveyed quotes: the customer call-back is next.</param>
/// <param name="AwaitingConfirmation">Recalled quotes: the customer decision is next.</param>
/// <param name="ConfirmedLast30Days">Quotes confirmed in the last 30 days.</param>
/// <param name="OldestOpen">The longest-waiting open quotes (up to 5).</param>
public record QuotePipelineDto(
    int AwaitingSurvey,
    int AwaitingRecall,
    int AwaitingConfirmation,
    int ConfirmedLast30Days,
    List<QuoteListItemDto> OldestOpen);

/// <summary>A lookup status code with how many records currently sit in it.</summary>
public record StatusCountDto(string Status, int Count);

/// <summary>A scheduled installation row on the dashboard (no sketch / PDF payload).</summary>
/// <param name="HalfDays">How long it lasts, in half-days from the start of <c>Slot</c>, when it goes on past that time band.</param>
/// <param name="Status">How far it has come, as on the calendar.</param>
public record DashboardInstallationDto(
    int Id,
    int QuoteId,
    string QuoteNumber,
    string ClientName,
    string? City,
    DateTime Date,
    string Slot,
    List<string> Installers,
    int? HalfDays,
    string Status);

/// <summary>One status change in the activity feed.</summary>
/// <param name="Kind"><c>Quote</c> or <c>Repair</c>.</param>
/// <param name="EntityId">Id of the quote / repair, for linking.</param>
/// <param name="Reference">Quote number (e.g. <c>12/3</c>) or repair id (e.g. <c>#45</c>).</param>
/// <param name="ClientName">Customer the record belongs to.</param>
/// <param name="Status">The status code moved to.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="ChangedBy">Who did it, when known.</param>
public record ActivityItemDto(
    string Kind,
    int EntityId,
    string Reference,
    string ClientName,
    string Status,
    DateTime OccurredAt,
    string? ChangedBy);
