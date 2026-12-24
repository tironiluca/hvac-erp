import { AuditAction, AuditChange, AuditEntry } from '../core/models/audit.model';
import { BackgroundJob } from '../core/models/background-job.model';
import { CompanyBranding, CurrentUser, PortalBranding } from '../core/models/branding.model';
import {
  ProductPrice,
  UnitMatrix,
  UnitMatrixListItem,
  UpdateUnitMatrixRequest,
} from '../core/models/catalogue.model';
import {
  Client,
  ClientAppointment,
  ClientDataExport,
  ClientDocument,
  ClientFGasRecord,
  ClientOverview,
  ClientMatch,
  ClientDuplicate,
  ClientField,
  ClientMatchRequest,
  ClientMergePreview,
  ClientMergeSide,
  MergeClientsRequest,
} from '../core/models/client.model';
import { ActivityItem, Attention, AttentionKind, Dashboard } from '../core/models/dashboard.model';
import type {
  CrewUse,
  FunFacts,
  Operations,
  SalesBreakdown,
  SalesCycle,
  SalesDimension,
  Statistics,
  StatisticsMonth,
  StatisticsWeek,
} from '../core/models/statistics.model';
import { validSalesRange } from '../features/statistics/sales-report';
import { ErpConnection, ErpExportList } from '../core/models/erp-export.model';
import {
  FGasRecord,
  FGasRegisterItem,
  FGasTotal,
  UpsertFGasRecordRequest,
} from '../core/models/fgas-record.model';
import { PagedResult } from '../core/models/paging.model';
import {
  Appointment,
  RescheduleAppointmentRequest,
  SaveTimeBlockRequest,
  ScheduleJobRequest,
  SetAppointmentStatusRequest,
  UnscheduledJob,
} from '../core/models/appointment.model';
import {
  InstallationEstimate,
  InstallationListItem,
  ScheduledInstallation,
  UpsertScheduledInstallationRequest,
} from '../core/models/installation.model';
import {
  ExtraType,
  IncentiveScheme,
  CreateRefrigerantRequest,
  FGasRecordType,
  Installer,
  LookupItem,
  MAX_CREW,
  Refrigerant,
  Operator,
  Product,
  RepairStatusLookup,
  ServiceItem,
  StructuralLookup,
  VatOptionLookup,
} from '../core/models/lookup.model';
import {
  AttentionLimits,
  CompanyDetail,
  InstallationTimes,
  Member,
  StoreDetail,
  TenantSummary,
} from '../core/models/admin.model';
import { PdfTemplate } from '../core/models/pdf-template.model';
import {
  QuoteDetail,
  QuoteFollowUp,
  QuoteListItem,
  QuoteStatus,
  RecallQuoteRequest,
  SaveFollowUpRequest,
  UpsertQuoteRequest,
} from '../core/models/quote.model';
import {
  RepairDetail,
  RepairListItem,
  RepairScheduleEntry,
  SaveRepairScheduleEntryRequest,
  UpsertRepairRequest,
} from '../core/models/repair.model';
import { DayOff, SaveDayOffRequest } from '../core/models/day-off.model';
import { ScheduleConflict } from '../core/models/schedule-conflict.model';
import { certificateState } from '../core/utils/certificate.util';
import { toLocalDateIso } from '../core/utils/date.util';
import { isOver } from '../shared/appointment-status/appointment-status';
import { timeOff } from '../shared/days-off/days-off';
import {
  daysOf,
  MAX_HALF_DAYS,
  PlannedDay,
  PlannedTime,
  startingSlot,
} from '../shared/planned-time/planned-time';
import { estimateQuotePrice } from '../features/quotes/quote-price-estimate';
import { matrixProblem } from '../shared/unit-matrix/unit-matrix';
import { DemoData, shiftDates, weeksSince } from './demo-data';

/** One call to the API, as the demo sees it: the path after `/api`, the query and the JSON body. */
export interface DemoRequest {
  method: string;
  path: string;
  params: URLSearchParams;
  body: unknown;
}

export interface DemoResponse {
  status: number;
  body: unknown;
}

/** Said, with a 400, to anything the demo cannot do without the real API (PDFs, uploads, the ERP). */
export const NOT_IN_DEMO =
  'Not available in the demo: this needs the real API (PDFs, uploads and the ERP run on the server). Everything else works and stays in this tab.';

const DEMO_USER = 'demo@example.com';
const DEMO_NAME = 'Demo user';
/** The signed-in visitor of `DemoAuthService`. */
const DEMO_USER_ID = memberUserId(1);

type Row = { id: number } & Record<string, unknown>;
/** Records added during the visit are numbered from here on. */
const FIRST_NEW_ID = 100_000;
const PRICE_FIELDS = [
  'price',
  'pricePrepared',
  'priceNotPrepared',
  'hydronicPrice',
  'extraPrice',
] as const;

type Handler = (match: RegExpExecArray, request: DemoRequest) => DemoResponse;

const ok = (body: unknown): DemoResponse => ({ status: 200, body });
const noContent = (): DemoResponse => ({ status: 204, body: null });
const problem = (status: number, detail: string): DemoResponse => ({
  status,
  body: { status, title: detail, detail },
});
const notFound = () => problem(404, 'Not found in the demo data.');
const notInDemo = () => problem(400, NOT_IN_DEMO);

const day = (iso: string | null | undefined) => (iso ?? '').slice(0, 10);
const lower = (value: unknown) => String(value ?? '').toLowerCase();
const clone = <T>(value: T): T => structuredClone(value);
/** A tax code or VAT number as compared: letters and digits, without the country in front of a VAT number. */
const taxCodeKey = (value?: string | null) =>
  (value ?? '')
    .replace(/[^a-z\d]/gi, '')
    .toUpperCase()
    .replace(/^[A-Z]{2}(?=\d{8,}$)/, '');
const differentTaxCodes = (a: Client, b: Client) =>
  !!taxCodeKey(a.taxCode) &&
  !!taxCodeKey(b.taxCode) &&
  taxCodeKey(a.taxCode) !== taxCodeKey(b.taxCode);
const pairKey = (a: number, b: number) => `${Math.min(a, b)}-${Math.max(a, b)}`;

const OVER =
  'This appointment is over. To change when or who, set it back to planned, or plan another one.';
/** The status of what was just planned. */
/** Up to the next one, the last without an end; as `SalesDimension.PriceRange` in the API. */
const PRICE_RANGES = ['0-1000', '1000-2000', '2000-3000', '3000-5000', '5000-10000', '10000-'];

const WEEKDAYS = [
  'Sunday',
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
  'Saturday',
] as const;

/** When a quote was confirmed for the first time; Infinity when it never was. */
function firstYes(q: QuoteDetail): number {
  return Math.min(
    ...q.statusEvents.filter((e) => e.status === 'Confirmed').map((e) => Date.parse(e.occurredAt)),
  );
}

/** The middle of some durations, to one decimal; null without any. */
function median(values: number[]): number | null {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted.length
    ? Math.round((sorted[(sorted.length - 1) >> 1] + sorted[sorted.length >> 1]) * 5) / 10
    : null;
}

const PLANNED = { status: 'Planned', statusReason: null, statusAt: null } as const;
/** Moved to another time, nobody is on the way or at work any more. */
const startsAnew = (before: PlannedTime, after: PlannedTime) =>
  day(before.date) === day(after.date) && before.slot === after.slot ? {} : PLANNED;
const samePeople = (installers: { id: number }[], ids: number[]) =>
  installers.length === new Set(ids).size && installers.every((x) => ids.includes(x.id));

const visitTime = (visit: SaveRepairScheduleEntryRequest): PlannedTime => ({
  date: visit.date,
  slot: visit.slot ?? null,
});

const sameTime = (a: PlannedTime, b: PlannedTime) =>
  day(a.date) === day(b.date) && a.slot === b.slot && (a.halfDays ?? null) === (b.halfDays ?? null);

const overlap = (a: PlannedDay, b: PlannedDay | undefined, bothVisits: boolean) =>
  !!b &&
  (a.slot === 'FullDay' ||
    b.slot === 'FullDay' ||
    (!bothVisits && a.slot !== null && a.slot === b.slot));

/**
 * The API of the try-it demo, in the browser: list endpoints with the real paging, sorting, search
 * and filters (docs/features.md, *Paging, sorting and filters*), detail endpoints, and edits kept in memory for the
 * visit. Quotes are priced by the SPA's own estimate, which mirrors `QuotePricingService`.
 */
export class DemoApi {
  private readonly now: () => Date;
  private readonly responses = new Map<string, unknown>();
  private readonly clients: Client[];
  private readonly quotes: QuoteDetail[];
  private readonly repairs: RepairDetail[];
  private readonly installations: ScheduledInstallation[];
  private readonly blocks: Appointment[];
  private readonly daysOff: DayOff[];
  private readonly fgas: FGasRecord[];
  private readonly products: Product[];
  private readonly reference: Record<string, Row[]>;
  private readonly audit: AuditEntry[];
  private readonly templates: PdfTemplate[];
  private readonly members: Member[];
  private readonly repairEvents: ActivityItem[] = [];
  private readonly productPrices = new Map<number, ProductPrice[]>();
  /** The codes of merged clients, by the client each became. */
  private formerCodes: { clientId: number; code: string }[] = [];
  /** Pairs said not to be the same, as `lower-higher` ids. */
  private readonly distinctClients = new Set<string>();
  private nextId = FIRST_NEW_ID;
  private readonly routes: [string, RegExp, Handler][] = [];

  constructor(raw: DemoData, now: () => Date = () => new Date()) {
    this.now = now;
    const data = shiftDates(clone(raw), 7 * weeksSince(raw.recordedAt, now()));
    for (const [path, body] of Object.entries(data.responses)) {
      this.responses.set(path.replace(/^\/api/, ''), body);
    }
    this.clients = data.clients;
    this.quotes = data.quotes;
    this.addFollowUps();
    this.repairs = data.repairs;
    this.installations = data.installations;
    this.blocks = data.blocks;
    // A holiday of every year is on its own date, not moved to the visit.
    this.daysOff = data.daysOff.map((d, i) => (d.everyYear ? clone(raw.daysOff[i]) : d));
    this.fgas = data.fgasRecords;
    this.products = data.products;
    this.reference = data.reference as Record<string, Row[]>;
    // One list for Settings and the pickers, so an installer's new crew or store shows on the calendar.
    this.responses.set('/lookups/installers', this.reference['installers']);
    this.audit = data.auditEntries;
    this.responses.set('/erp-exports', data.erpExports);
    this.templates = (this.get<{ id: number }[]>('/pdf-templates') ?? [])
      .map((t) => this.get<PdfTemplate>(`/pdf-templates/${t.id}`))
      .filter((t): t is PdfTemplate => !!t);
    this.members = [
      member(1, DEMO_USER, DEMO_NAME, 'Admin', true),
      member(2, 'sales@example.com', 'Sales colleague', 'Sales', false),
      member(3, 'warehouse@example.com', 'Warehouse colleague', 'Warehouse', false),
    ];
    this.register();
  }

  /** Answers one call. Unknown reads are 404s and unknown writes 400s, both said in the console. */
  handle(request: DemoRequest): DemoResponse {
    const method = request.method.toUpperCase();
    for (const [m, pattern, handler] of this.routes) {
      if (m !== method) continue;
      const match = pattern.exec(request.path);
      if (match) return clone(handler(match, request));
    }
    console.warn(`[demo] no handler for ${method} ${request.path}`);
    return method === 'GET' ? notFound() : notInDemo();
  }

  // ---- Routing ---------------------------------------------------------------------------------

  private on(method: string, path: string, handler: Handler): void {
    const pattern = new RegExp(`^${path.replace(/\{(\w+)\}/g, '([^/]+)')}$`);
    this.routes.push([method, pattern, handler]);
  }

  private register(): void {
    this.on('GET', '/me', () => ok(this.me()));
    this.on('GET', '/dashboard', (_, r) =>
      ok(this.dashboard(r.params.get('weekStart'), r.params.get('today'))),
    );
    this.on('GET', '/dashboard/attention', (_, r) =>
      ok(this.attention(day(r.params.get('today')))),
    );
    this.on('GET', '/statistics/breakdown', (_, r) => this.salesBreakdown(r.params));
    this.on('GET', '/statistics/operations', (_, r) => this.operations(r.params));
    this.on('GET', '/statistics/fun-facts', (_, r) => this.funFacts(r.params));
    this.on('GET', '/statistics', (_, r) => this.statistics(r.params));
    this.on('GET', '/search', (_, r) =>
      ok(this.search(r.params.get('q') ?? '', Number(r.params.get('limit') ?? 5))),
    );

    // Clients
    this.on('GET', '/clients', (_, r) =>
      this.page(this.clients, r.params, {
        sorts: {
          fullName: (c) => c.fullName,
          code: (c) => c.code,
          city: (c) => c.city,
          source: (c) => c.sourceDescription,
        },
        defaultSort: 'fullName',
        search: (c, t) =>
          [c.fullName, c.code, c.phone, c.mobile, ...this.formerCodesOf(c.id)].some((v) =>
            lower(v).includes(t),
          ),
        filters: {
          sourceId: (c, v) => String(c.sourceId) === v,
          city: (c, v) => lower(c.city) === lower(v),
        },
      }),
    );
    this.on('GET', '/clients/{id}/export', (m) => this.clientExport(+m[1]));
    this.on('GET', '/clients/{id}/overview', (m) => this.found(this.clientOverview(+m[1])));
    this.on('GET', '/clients/duplicates', (_, r) => {
      const pairs = this.clientDuplicates();
      const [page, size] = [Number(r.params.get('page') ?? 1), Number(r.params.get('size') ?? 25)];
      return ok({
        items: pairs.slice((page - 1) * size, page * size),
        total: pairs.length,
        page,
        size,
      });
    });
    this.on('PUT', '/clients/duplicates/distinct', (_, r) => {
      const { firstId, secondId, distinct } = r.body as {
        firstId: number;
        secondId: number;
        distinct: boolean;
      };
      const pair = pairKey(firstId, secondId);
      if (distinct) this.distinctClients.add(pair);
      else this.distinctClients.delete(pair);
      return noContent();
    });
    this.on('GET', '/clients/{id}/merge/{otherId}', (m) =>
      this.found(this.mergePreview(+m[1], +m[2])),
    );
    this.on('POST', '/clients/{id}/merge', (m, r) =>
      this.mergeClients(+m[1], r.body as MergeClientsRequest),
    );
    this.on('GET', '/clients/{id}', (m) => this.found(this.clients.find((c) => c.id === +m[1])));
    this.on('POST', '/clients/matches', (_, r) =>
      ok(this.clientMatches(r.body as ClientMatchRequest)),
    );
    this.on('POST', '/clients', (_, r) => ok(this.saveClient(null, r.body as Client)));
    this.on('PUT', '/clients/{id}', (m, r) =>
      this.withRow(this.clients, +m[1], () => ok(this.saveClient(+m[1], r.body as Client))),
    );
    this.on('DELETE', '/clients/{id}', (m) => {
      const id = +m[1];
      if (
        this.quotes.some((q) => q.clientId === id) ||
        this.repairs.some((r) => r.clientId === id)
      ) {
        return problem(409, 'This client has quotes or repairs, so it cannot be deleted.');
      }
      return this.remove(this.clients, id, 'Client');
    });

    // Quotes
    this.on('GET', '/quotes', (_, r) => {
      const by = r.params.get('followUpBy');
      const mine = r.params.get('followUpMine') === 'true';
      const quotes = this.needingAttention(r.params, this.quotes).filter(
        (q) => !by || q.followUps.some((f) => isDue(f, day(by), mine)),
      );
      return this.page(
        quotes.map((q) => this.quoteListItem(q)),
        r.params,
        {
          sorts: {
            createdAt: (q) => q.createdAt,
            number: (q) => q.number * 10_000 + q.version * 100 + q.revision,
            client: (q) => q.clientName,
            department: (q) => q.department,
            status: (q) => q.currentStatus,
            finalPrice: (q) => q.finalPrice,
            store: (q) => q.storeName,
          },
          defaultSort: 'createdAt:desc',
          search: (q, t) =>
            String(q.number).includes(t) ||
            lower(q.clientName).includes(t) ||
            lower(q.clientCode).includes(t),
          filters: {
            clientId: (q, v) => String(q.clientId) === v,
            status: (q, v) => q.currentStatus === v,
            department: (q, v) => q.department === v,
            storeId: (q, v) => String(q.storeId) === v,
          },
        },
      );
    });
    this.on('GET', '/quotes/{id}/erp-export', () => ok(null));
    this.on('GET', '/quotes/{id}', (m) => this.found(this.quotes.find((q) => q.id === +m[1])));
    this.on('POST', '/quotes', (_, r) => {
      const body = r.body as UpsertQuoteRequest;
      return this.unitsRefused(body.products ?? []) ?? ok(this.saveQuote(null, body));
    });
    this.on('PUT', '/quotes/{id}', (m, r) => {
      const body = r.body as UpsertQuoteRequest;
      return this.withRow(
        this.quotes,
        +m[1],
        () => this.unitsRefused(body.products ?? []) ?? ok(this.saveQuote(+m[1], body)),
      );
    });
    this.on('GET', '/quotes/{id}/installation-estimate', (m) =>
      this.withRow(this.quotes, +m[1], (q) => ok(this.estimateInstallation(q))),
    );
    this.on('GET', '/quotes/{id}/series', (m) =>
      this.withRow(this.quotes, +m[1], (q) =>
        ok(
          this.quotes
            .filter((x) => x.number === q.number && this.sameStore(x, q))
            .sort((a, b) => a.version - b.version || a.revision - b.revision)
            .map((x) => this.quoteListItem(x)),
        ),
      ),
    );
    this.on('POST', '/quotes/{id}/revisions', (m) => this.copyQuote(+m[1], 'revision'));
    this.on('POST', '/quotes/{id}/versions', (m) => this.copyQuote(+m[1], 'version'));
    this.on('POST', '/quotes/{id}/duplicates', (m, r) =>
      this.copyQuote(+m[1], 'duplicate', (r.body as { clientId?: number })?.clientId),
    );
    this.on('POST', '/quotes/{id}/survey', (m) => this.moveQuote(+m[1], 'SurveyDone'));
    this.on('POST', '/quotes/{id}/recall', (m, r) => {
      const { notes, followUpDate } = r.body as RecallQuoteRequest;
      const quote = this.quotes.find((q) => q.id === +m[1]);
      if (quote && followUpDate) this.putFollowUp(quote, { dueDate: followUpDate, note: notes });
      return this.moveQuote(+m[1], 'Recalled', notes ?? undefined);
    });
    this.on('GET', '/quotes/{id}/follow-ups/owners', () =>
      ok(
        this.members
          .filter((x) => x.role !== 'Warehouse')
          .map((x) => ({ id: x.userId, name: x.displayName })),
      ),
    );
    this.on('POST', '/quotes/{id}/follow-ups', (m, r) =>
      this.withRow(this.quotes, +m[1], (q) =>
        ok(this.putFollowUp(q, r.body as SaveFollowUpRequest)),
      ),
    );
    this.on('PUT', '/quotes/{id}/follow-ups/{followUp}', (m, r) =>
      this.withFollowUp(m, (q, f) => ok(this.putFollowUp(q, r.body as SaveFollowUpRequest, f))),
    );
    for (const [method, done] of [
      ['POST', true],
      ['DELETE', false],
    ] as const) {
      this.on(method, '/quotes/{id}/follow-ups/{followUp}/done', (m) =>
        this.withFollowUp(m, (q, f) => {
          Object.assign(f, {
            doneAt: done ? this.now().toISOString() : null,
            doneBy: done ? DEMO_NAME : null,
          });
          q.followUps.sort(byFollowUp);
          return ok(f);
        }),
      );
    }
    this.on('DELETE', '/quotes/{id}/follow-ups/{followUp}', (m) =>
      this.withFollowUp(m, (q, f) => {
        q.followUps = q.followUps.filter((x) => x !== f);
        return noContent();
      }),
    );
    this.on('POST', '/quotes/{id}/confirm', (m) => this.moveQuote(+m[1], 'Confirmed'));
    this.on('POST', '/quotes/{id}/incentives/{scheme}/confirmation', (m) =>
      this.withRow(this.quotes, +m[1], (q) => {
        const incentive = q.incentives.find((i) => i.incentiveSchemeId === +m[2]);
        if (incentive) incentive.confirmed = true;
        return noContent();
      }),
    );
    this.on('DELETE', '/quotes/{id}', (m) => {
      const id = +m[1];
      if (this.quotes.some((q) => q.parentQuoteId === id)) {
        return problem(
          400,
          'Other versions or revisions were made from this quote — delete those first.',
        );
      }
      if (this.fgas.some((f) => f.quoteId === id)) {
        return problem(
          400,
          'This quote has F-Gas records, which must be kept, so it can no longer be deleted.',
        );
      }
      for (let i = this.installations.length - 1; i >= 0; i--) {
        if (this.installations[i].quoteId === id) this.installations.splice(i, 1);
      }
      return this.remove(this.quotes, id, 'Quote');
    });

    // Repairs
    this.on('GET', '/repairs', (_, r) =>
      this.page(
        this.needingAttention(r.params, this.repairs).map((x) => this.repairListItem(x)),
        r.params,
        {
          sorts: {
            insertedAt: (x) => x.insertedAt,
            type: (x) => x.type,
            client: (x) => x.clientName,
            brand: (x) => x.brand,
            status: (x) => x.status,
            total: (x) => x.total,
            store: (x) => x.storeName,
          },
          defaultSort: 'insertedAt:desc',
          search: (x, t) =>
            String(x.id) === t ||
            [x.clientName, x.brand, x.description].some((v) => lower(v).includes(t)),
          filters: {
            clientId: (x, v) => String(x.clientId) === v,
            status: (x, v) => x.status === v,
            type: (x, v) => x.type === v,
            urgent: (x, v) => String(x.urgent) === v,
            storeId: (x, v) => String(x.storeId) === v,
          },
        },
      ),
    );
    this.on('GET', '/repairs/{id}', (m) => this.found(this.repairs.find((x) => x.id === +m[1])));
    this.on('POST', '/repairs/status', (_, r) => {
      const { ids, status } = r.body as { ids: number[]; status: RepairDetail['status'] };
      let changed = 0;
      for (const repair of this.repairs.filter((x) => ids.includes(x.id))) {
        if (repair.status !== status) {
          this.setRepairStatus(repair, status);
          changed++;
        }
      }
      return ok({ changed, unchanged: ids.length - changed });
    });
    this.on('POST', '/repairs', (_, r) => ok(this.saveRepair(null, r.body as UpsertRepairRequest)));
    this.on('PUT', '/repairs/{id}', (m, r) =>
      this.withRow(this.repairs, +m[1], () =>
        ok(this.saveRepair(+m[1], r.body as UpsertRepairRequest)),
      ),
    );
    this.on('POST', '/repairs/{id}/status', (m, r) =>
      this.withRow(this.repairs, +m[1], (x) => {
        this.setRepairStatus(x, (r.body as { status: RepairDetail['status'] }).status);
        return noContent();
      }),
    );
    this.on('POST', '/repairs/{id}/schedule', (m, r) =>
      this.withRow(this.repairs, +m[1], (x) => {
        const body = r.body as SaveRepairScheduleEntryRequest;
        const clash = this.visitClash(body);
        if (clash) return clash;
        const entry = { id: this.id(), ...this.visitOf(body) };
        x.scheduleEntries.push(entry);
        return ok(entry);
      }),
    );
    this.on('PUT', '/repairs/{id}/schedule/{entryId}', (m, r) =>
      this.withRow(this.repairs, +m[1], (x) =>
        this.withRow(x.scheduleEntries, +m[2], (entry) => {
          const body = r.body as SaveRepairScheduleEntryRequest;
          const changed =
            entry.installerId !== (body.installerId ?? null) || !sameTime(entry, visitTime(body));
          const clash = changed ? this.visitClash(body, entry) : null;
          if (changed && isOver(entry)) return problem(400, OVER);
          if (clash) return clash;
          return ok(Object.assign(entry, this.visitOf(body, entry)));
        }),
      ),
    );
    this.on('DELETE', '/repairs/{id}/schedule/{entryId}', (m) =>
      this.withRow(this.repairs, +m[1], (x) =>
        this.remove(x.scheduleEntries, +m[2], 'RepairScheduleEntry'),
      ),
    );
    this.on('DELETE', '/repairs/{id}', (m) =>
      this.fgas.some((f) => f.repairId === +m[1])
        ? problem(
            400,
            'This repair has F-Gas records, which must be kept, so it can no longer be deleted.',
          )
        : this.remove(this.repairs, +m[1], 'Repair'),
    );

    // Installations
    this.on('GET', '/installations', (_, r) =>
      this.page(
        this.needingAttention(r.params, this.installations).map((i) =>
          this.installationListItem(i),
        ),
        r.params,
        {
          sorts: { date: (i) => i.date, client: (i) => i.clientName, store: (i) => i.storeName },
          defaultSort: 'date:desc',
          search: (i, t) => lower(i.quoteNumber).includes(t) || lower(i.clientName).includes(t),
          filters: {
            from: (i, v) => daysOf(i).at(-1)!.day >= v,
            to: (i, v) => day(i.date) <= v,
            status: (i, v) => i.status === v,
            hasReportPdf: (i, v) => String(i.hasReportPdf) === v,
            storeId: (i, v) => String(i.storeId) === v,
            quoteId: (i, v) => String(i.quoteId) === v,
          },
        },
      ),
    );
    this.on('GET', '/installations/{id}', (m) =>
      this.found(this.installations.find((i) => i.id === +m[1])),
    );
    this.on('POST', '/installations', (_, r) =>
      this.saveInstallation(null, r.body as UpsertScheduledInstallationRequest),
    );
    this.on('PUT', '/installations/{id}', (m, r) =>
      this.withRow(this.installations, +m[1], () =>
        this.saveInstallation(+m[1], r.body as UpsertScheduledInstallationRequest),
      ),
    );
    this.on('DELETE', '/installations/{id}', (m) =>
      this.remove(this.installations, +m[1], 'ScheduledInstallation'),
    );

    // The calendar: installations, repair visits and reserved time
    this.on('GET', '/appointments', (_, r) => {
      const from = day(r.params.get('from'));
      const to = day(r.params.get('to'));
      return ok(
        this.appointments().filter((a) => daysOf(a).some((d) => d.day >= from && d.day <= to)),
      );
    });
    const priority = (j: UnscheduledJob) => `${j.urgent ? 0 : 1}${j.since}`;
    this.on('GET', '/appointments/unscheduled', (_, r) =>
      this.page(
        this.unscheduledJobs().sort((a, b) => priority(a).localeCompare(priority(b))),
        r.params,
        {
          sorts: {
            priority,
            since: (j) => j.since,
            client: (j) => j.clientName,
            // Each city keeps the order above: sorting leaves equal rows as they were.
            city: (j) => lower(j.city).trim(),
          },
          defaultSort: 'priority',
          search: (j, term) =>
            [j.clientName, j.city, j.reference].some((x) => lower(x).includes(term)),
          filters: { type: (j, value) => j.type === value },
        },
      ),
    );
    this.on('POST', '/appointments', (_, r) => this.scheduleJob(r.body as ScheduleJobRequest));
    this.on('PATCH', '/appointments/{id}/schedule', (m, r) =>
      this.moveAppointment(+m[1], r.body as RescheduleAppointmentRequest),
    );
    this.on('PATCH', '/appointments/{id}/status', (m, r) =>
      this.setStatus(+m[1], r.body as SetAppointmentStatusRequest),
    );
    this.on('POST', '/appointments/blocks', (_, r) =>
      this.saveBlock(null, r.body as SaveTimeBlockRequest),
    );
    this.on('PUT', '/appointments/blocks/{id}', (m, r) =>
      this.withRow(this.blocks, +m[1], (block) =>
        this.saveBlock(block, r.body as SaveTimeBlockRequest),
      ),
    );
    this.on('DELETE', '/appointments/blocks/{id}', (m) =>
      this.remove(this.blocks, +m[1], 'TimeBlock'),
    );
    this.on('GET', '/days-off', (_, r) =>
      this.page(this.daysOff, r.params, {
        sorts: { firstDay: (d) => d.firstDay, lastDay: (d) => d.lastDay },
        defaultSort: 'firstDay',
        search: (d, t) => [d.name, d.installerName].some((v) => lower(v).includes(t)),
        filters: {
          installerId: (d, v) => String(d.installerId) === v,
          from: (d, v) => d.everyYear || day(d.lastDay) >= day(v),
        },
      }),
    );
    this.on('GET', '/days-off/calendar', (_, r) =>
      ok(this.offBetween(day(r.params.get('from')), day(r.params.get('to')))),
    );
    this.on('POST', '/days-off', (_, r) => this.saveDayOff(null, r.body as SaveDayOffRequest));
    this.on('PUT', '/days-off/{id}', (m, r) =>
      this.withRow(this.daysOff, +m[1], (entry) =>
        this.saveDayOff(entry, r.body as SaveDayOffRequest),
      ),
    );
    this.on('DELETE', '/days-off/{id}', (m) => this.remove(this.daysOff, +m[1], 'DayOff'));

    // Documents and uploads need the server.
    for (const path of [
      '/quotes/{id}/pdf',
      '/repairs/{id}/pdf',
      '/installations/{id}/pdf',
      '/quotes/{id}/attachments',
      '/quotes/{id}/erp-export',
      '/quotes/{id}/erp-export/status',
      '/branding/assets/{kind}',
      '/admin/branding/assets/{kind}',
      '/pdf-templates/preview',
    ]) {
      this.on('POST', path, () => notInDemo());
    }
    for (const path of [
      '/quotes/{id}/pdf-url',
      '/repairs/{id}/pdf-url',
      '/installations/{id}/pdf-url',
      '/quotes/{id}/attachments/{a}/url',
    ]) {
      this.on('GET', path, () => notInDemo());
    }
    this.on('DELETE', '/quotes/{id}/attachments/{a}', () => notInDemo());
    this.on('PUT', '/admin/products/{id}/photo', () => notInDemo());
    this.on('GET', '/admin/products/{id}/prices', (m) =>
      this.withRow(this.reference['products'], +m[1], (row) => ok(this.pricesOf(row))),
    );

    // F-Gas records
    this.on('GET', '/fgas-records', (_, r) => {
      const quoteId = r.params.get('quoteId');
      const repairId = r.params.get('repairId');
      return ok(
        this.fgas.filter((f) =>
          quoteId ? String(f.quoteId) === quoteId : String(f.repairId) === repairId,
        ),
      );
    });
    this.on('GET', '/fgas-records/register', (_, r) => this.fgasRegister(r.params));
    this.on('GET', '/fgas-records/register/totals', (_, r) => ok(this.fgasTotals(r.params)));
    this.on('POST', '/fgas-records', (_, r) => {
      const body = r.body as UpsertFGasRecordRequest;
      const gas = this.get<Refrigerant[]>('/lookups/refrigerants')?.find(
        (g) => g.active && g.code === body.gasType,
      );
      if (!gas)
        return problem(
          400,
          `'${body.gasType}' is not a refrigerant of the list. A platform administrator can add it.`,
        );
      const technician = this.reference['installers'].find(
        (i) => i.id === body.technicianId,
      ) as unknown as Installer | undefined;
      const company = this.get<CompanyDetail>('/admin/company');
      const record: FGasRecord = {
        id: this.id(),
        quoteId: body.quoteId ?? null,
        repairId: body.repairId ?? null,
        gasType: gas.code,
        type: body.type,
        kilogramsOfGas: body.kilogramsOfGas,
        co2EquivalentTonnes: (body.kilogramsOfGas * gas.gwp) / 1000,
        leakFound: body.leakFound ?? null,
        hasExtraCharge: body.hasExtraCharge,
        recordedAt: this.now().toISOString(),
        signature: {
          technicianId: technician?.id ?? null,
          technicianName: technician?.name ?? null,
          technicianCertificate: this.validCertificate(technician),
          companyCertificate: this.validCertificate(company),
        },
        void: null,
      };
      this.fgas.push(record);
      this.log('FGasRecord', record.id, 'Created');
      return ok(record);
    });
    this.on('POST', '/fgas-records/{id}/void', (m, r) => {
      const record = this.fgas.find((f) => f.id === +m[1]);
      if (!record) return notFound();
      if (record.void) return problem(409, 'This F-Gas record is already voided.');
      record.void = {
        voidedAt: this.now().toISOString(),
        voidedBy: DEMO_NAME,
        reason: (r.body as { reason: string }).reason,
      };
      return ok(record);
    });

    // Lookups: recorded, except the catalogue picker, which searches.
    this.on('GET', '/lookups/products', (_, r) => ok(this.productLookup(r.params)));
    this.on('GET', '/lookups/products/{id}/matrix', (m) =>
      this.withRow(this.products, +m[1], () => ok(this.unitMatrix(+m[1]))),
    );
    this.on('GET', '/lookups/{kind}', (m) => this.found(this.get(`/lookups/${m[1]}`)));

    // Branding
    this.on('GET', '/branding', () => ok(this.get('/branding/current')));
    this.on('GET', '/branding/current', () => ok(this.currentBranding()));
    this.on('PUT', '/branding', (_, r) => {
      const portal = {
        ...this.get<PortalBranding>('/branding/current')!,
        ...(r.body as object),
        updatedAt: this.now().toISOString(),
      };
      this.responses.set('/branding/current', portal);
      return ok(portal);
    });
    this.on('GET', '/admin/branding', () => ok(this.get('/admin/branding')));
    this.on('PUT', '/admin/branding', (_, r) => {
      const company = {
        ...this.get<CompanyBranding>('/admin/branding')!,
        ...(r.body as object),
        customized: true,
        updatedAt: this.now().toISOString(),
      };
      this.responses.set('/admin/branding', company);
      this.log('TenantBranding', 1, 'Updated');
      return ok(company);
    });
    this.on('DELETE', '/admin/branding', () => {
      this.responses.set('/admin/branding', {
        ...this.get<CompanyBranding>('/admin/branding')!,
        customized: false,
        updatedAt: null,
      });
      return noContent();
    });

    // The company
    this.on('GET', '/admin/company', () => ok(this.get('/admin/company')));
    this.on('PUT', '/admin/company', (_, r) => {
      const before = this.get<CompanyDetail>('/admin/company')!;
      const company = { ...before, ...(r.body as object) };
      this.responses.set('/admin/company', company);
      this.log('Tenant', company.id, 'Updated', diff(before, company));
      return ok(company);
    });
    this.on('GET', '/admin/stores', () => ok(this.get('/admin/stores')));
    this.on('POST', '/admin/stores', (_, r) => {
      const store = { ...(r.body as object), id: this.id() } as StoreDetail;
      this.get<StoreDetail[]>('/admin/stores')!.push(store);
      this.log('Store', store.id, 'Created');
      return ok(store);
    });
    this.on('PUT', '/admin/stores/{id}', (m, r) =>
      this.withRow(this.get<Row[]>('/admin/stores')!, +m[1], (s) => {
        Object.assign(s, r.body);
        this.log('Store', s.id, 'Updated');
        return ok(s);
      }),
    );
    this.on('GET', '/admin/members', () => ok(this.members));
    this.on('POST', '/admin/members', (_, r) => {
      const body = r.body as { email: string } & Partial<Member>;
      const added = {
        ...member(this.id(), body.email, body.email.split('@')[0], body.role ?? 'Sales', false),
        ...body,
        isYou: false,
      };
      this.members.push(added as Member);
      this.log('TenantMembership', added.id, 'Created');
      return ok(added);
    });
    this.on('PUT', '/admin/members/{id}', (m, r) =>
      this.withRow(this.members as unknown as Row[], +m[1], (x) => {
        Object.assign(x, r.body);
        return ok(x);
      }),
    );
    this.on('DELETE', '/admin/members/{id}', (m) => {
      if (this.members.find((x) => x.id === +m[1])?.isYou)
        return problem(400, 'You cannot remove yourself.');
      return this.remove(this.members as unknown as Row[], +m[1], 'TenantMembership');
    });
    this.on('GET', '/admin/unit-matrices', () => ok(this.unitMatrices()));
    this.on('PUT', '/admin/unit-matrices/{id}', (m, r) =>
      this.withRow(this.products, +m[1], (outdoor) =>
        ok(this.saveUnitMatrix(outdoor, r.body as UpdateUnitMatrixRequest)),
      ),
    );
    this.on('POST', '/admin/unit-matrices/import', notInDemo);
    this.on('DELETE', '/admin/unit-matrices/{id}', (m) => {
      this.responses.set(
        '/admin/unit-matrices',
        this.unitMatrices().filter((x) => x.productId !== +m[1]),
      );
      this.responses.delete(`/lookups/products/${+m[1]}/matrix`);
      this.log('OutdoorUnitMatrix', +m[1], 'Deleted');
      return noContent();
    });
    this.on('GET', '/admin/installation-times', () => ok(this.get('/admin/installation-times')));
    this.on('PUT', '/admin/installation-times', (_, r) => {
      const before = this.get<InstallationTimes>('/admin/installation-times')!;
      const times = r.body as InstallationTimes;
      this.responses.set('/admin/installation-times', times);
      this.log('InstallationTimes', 1, 'Updated', diff(before, times));
      return ok(times);
    });
    this.on('GET', '/admin/attention-limits', () => ok(this.attentionLimits()));
    this.on('PUT', '/admin/attention-limits', (_, r) => {
      const [before, limits] = [this.attentionLimits(), r.body as AttentionLimits];
      if (limits.quoteDays <= limits.idleQuoteDays)
        return problem(400, 'A quote must count for more days than it takes to be without news.');
      this.responses.set('/admin/attention-limits', limits);
      this.log('AttentionLimits', 1, 'Updated', diff(before, limits));
      return ok(limits);
    });
    this.on('GET', '/admin/erp-connection', () => ok(this.get('/admin/erp-connection')));
    this.on('PUT', '/admin/erp-connection', (_, r) => {
      const body = r.body as {
        enabled: boolean;
        baseUrl: string;
        apiKeyHeader: string | null;
        apiKey: string | null;
        removeApiKey: boolean;
      };
      const before = this.get<ErpConnection>('/admin/erp-connection')!;
      const connection: ErpConnection = {
        ...before,
        configured: true,
        enabled: body.enabled,
        baseUrl: body.baseUrl,
        apiKeyHeader: body.apiKeyHeader || 'X-Api-Key',
        hasApiKey: body.removeApiKey ? false : !!body.apiKey || before.hasApiKey,
        updatedAt: this.now().toISOString(),
        updatedBy: DEMO_NAME,
      };
      this.responses.set('/admin/erp-connection', connection);
      this.log('TenantErpConnection', 1, 'Updated');
      return ok(connection);
    });
    this.on('DELETE', '/admin/erp-connection', () => {
      this.responses.set('/admin/erp-connection', {
        ...this.get<ErpConnection>('/admin/erp-connection')!,
        configured: false,
        enabled: false,
        baseUrl: null,
        hasApiKey: false,
      });
      return noContent();
    });
    this.on('POST', '/admin/erp-connection/test', () =>
      ok({
        success: false,
        outcome: 'notSupported',
        message: 'The demo has no ERP to call.',
        statusCode: null,
        elapsedMs: 0,
      }),
    );
    this.on('GET', '/erp-exports', (_, r) => {
      const list = this.get<{ items: { status: string }[] }>('/erp-exports')!;
      const status = r.params.get('status');
      return ok(status ? { ...list, items: list.items.filter((i) => i.status === status) } : list);
    });
    this.on('POST', '/erp-exports/retry', () => ok({ requeued: 0 }));
    this.on('GET', '/audit-entries', (_, r) =>
      this.page(this.audit as unknown as (AuditEntry & Row)[], r.params, {
        sorts: {
          at: (a) => a.at,
          entity: (a) => a.entity,
          action: (a) => a.action,
          user: (a) => a.userName,
        },
        defaultSort: 'at:desc',
        search: (a, t) => lower(a.userName).includes(t),
        filters: {
          entity: (a, v) => a.entity === v,
          entityKey: (a, v) => a.entityKey === v,
          action: (a, v) => a.action === v,
        },
      }),
    );

    // Reference lists and the catalogue (`/admin/installers`, `/admin/service-items`, …)
    this.on('POST', '/admin/installers/{id}/calendar-feed', notInDemo);
    this.on('PUT', '/admin/installers/{id}/crew', (m, r) =>
      this.withRow(this.reference['installers'], +m[1], (installer) => {
        const crew = (r.body as { crew?: number | null } | null)?.crew ?? null;
        if (crew !== null && (!Number.isInteger(crew) || crew < 1 || crew > MAX_CREW)) {
          return problem(400, `A crew is a number from 1 to ${MAX_CREW}.`);
        }
        const before = { ...installer };
        installer['crew'] = crew;
        this.log('Installer', installer.id, 'Updated', diff(before, installer));
        return ok(installer);
      }),
    );
    this.on('GET', '/admin/{kind}', (m, r) => {
      const rows = this.reference[m[1]];
      if (!rows) return notFound();
      const keys = Object.keys(rows[0] ?? {});
      return this.page(rows, r.params, {
        sorts: {
          ...Object.fromEntries(keys.map((k) => [k, (row: Row) => row[k]])),
          store: (row: Row) => row['storeName'],
        },
        defaultSort: REFERENCE_DEFAULT_SORT[m[1]] ?? 'id',
        // Products are searched word by word, the other lists by the whole phrase.
        search: (row, t) =>
          (m[1] === 'products' ? t.split(/\s+/) : [t]).every((word) =>
            keys.some((k) => typeof row[k] === 'string' && lower(row[k]).includes(word)),
          ),
        filters: {
          active: (row, v) => String(row['active'] ?? true) === v,
          category: (row, v) => row['category'] === v,
          priceListId: (row, v) => String(row['priceListId']) === v,
          storeId: (row, v) => row['storeId'] == null || String(row['storeId']) === v,
        },
      });
    });
    this.on('POST', '/admin/{kind}', (m, r) => {
      const rows = this.reference[m[1]];
      if (!rows) return notInDemo();
      const row = { active: true, ...(r.body as object), id: this.id() } as Row;
      if (m[1] === 'installers') this.nameStore(row);
      rows.push(row);
      if (m[1] === 'products') this.offerProduct(row);
      this.log(REFERENCE_ENTITY[m[1]] ?? m[1], row.id, 'Created');
      return ok(row);
    });
    this.on('PUT', '/admin/{kind}/{id}', (m, r) => {
      const rows = this.reference[m[1]];
      if (!rows) return notInDemo();
      return this.withRow(rows, +m[2], (row) => {
        const before = { ...row };
        if (m[1] === 'products') this.datePrices(before, r.body as Row);
        Object.assign(row, r.body);
        if (m[1] === 'products') this.offerProduct(row);
        if (m[1] === 'installers') this.nameStore(row);
        this.log(REFERENCE_ENTITY[m[1]] ?? m[1], row.id, 'Updated', diff(before, row));
        return ok(row);
      });
    });
    this.on('DELETE', '/admin/{kind}/{id}', (m) => {
      const rows = this.reference[m[1]];
      if (m[1] === 'products') {
        const id = +m[2];
        if (this.quotes.some((q) => q.products.some((p) => p.productId === id))) {
          return problem(409, 'A quote names this product. Mark it inactive instead.');
        }
        this.products.splice(0, this.products.length, ...this.products.filter((p) => p.id !== id));
      }
      return rows ? this.remove(rows, +m[2], REFERENCE_ENTITY[m[1]] ?? m[1]) : notInDemo();
    });

    // PDF templates
    this.on('GET', '/pdf-templates', (_, r) => {
      const type = r.params.get('documentType');
      return ok(
        this.templates
          .filter((t) => !type || t.documentType === type)
          .map(({ definition: _, ...item }) => item),
      );
    });
    this.on('GET', '/pdf-templates/catalog', (_, r) =>
      this.found(this.get(`/pdf-templates/catalog?documentType=${r.params.get('documentType')}`)),
    );
    this.on('GET', '/pdf-templates/{id}', (m) =>
      this.found(this.templates.find((t) => t.id === +m[1])),
    );
    this.on('POST', '/pdf-templates', (_, r) =>
      ok(this.addTemplate(r.body as Partial<PdfTemplate>)),
    );
    this.on('PUT', '/pdf-templates/{id}', (m, r) =>
      this.withRow(this.templates as unknown as Row[], +m[1], (t) => {
        Object.assign(t, r.body, { updatedAt: this.now().toISOString(), updatedBy: DEMO_NAME });
        this.log('PdfTemplate', t.id, 'Updated');
        return ok(t);
      }),
    );
    this.on('POST', '/pdf-templates/{id}/duplicate', (m, r) =>
      this.withRow(this.templates as unknown as Row[], +m[1], (t) =>
        ok(
          this.addTemplate({
            ...clone(t),
            name: (r.body as { name?: string })?.name ?? `${t['name']} (copy)`,
          } as Partial<PdfTemplate>),
        ),
      ),
    );
    this.on('POST', '/pdf-templates/{id}/activate', (m) => {
      const template = this.templates.find((t) => t.id === +m[1]);
      if (!template) return notFound();
      for (const t of this.templates.filter((x) => x.documentType === template.documentType))
        t.isActive = t === template;
      return ok(template);
    });
    this.on('POST', '/pdf-templates/{id}/restore-defaults', (m) =>
      this.found(this.templates.find((t) => t.id === +m[1])),
    );
    this.on('DELETE', '/pdf-templates/{id}', (m) => {
      const template = this.templates.find((t) => t.id === +m[1]);
      if (template?.isSystemDefault || template?.isActive)
        return problem(409, 'The default or the active template cannot be deleted.');
      return this.remove(this.templates as unknown as Row[], +m[1], 'PdfTemplate');
    });

    // The deployment (platform administrators)
    this.on('GET', '/platform/tenants', () => ok(this.get('/platform/tenants')));
    this.on('POST', '/platform/tenants', (_, r) => {
      const body = r.body as { name: string; legalName?: string; vatNumber?: string };
      const tenant: TenantSummary = {
        id: this.id(),
        name: body.name,
        legalName: body.legalName ?? null,
        vatNumber: body.vatNumber ?? null,
        isActive: true,
        createdAt: this.now().toISOString(),
        stores: 1,
        members: 1,
      };
      this.get<TenantSummary[]>('/platform/tenants')!.push(tenant);
      this.log('Tenant', tenant.id, 'Created');
      return ok(tenant);
    });
    this.on('PUT', '/platform/tenants/{id}', (m, r) =>
      this.withRow(this.get<Row[]>('/platform/tenants')!, +m[1], (t) => {
        Object.assign(t, r.body);
        return ok(t);
      }),
    );
    this.on('GET', '/platform/jobs', () => {
      // No server behind the demo: the one job, as it stands where no company has its ERP connected.
      const seconds = (offset: number) =>
        new Date(this.now().getTime() + offset * 1000).toISOString();
      const job: BackgroundJob = {
        name: 'erp-export',
        lastStartedAt: seconds(-12),
        lastFinishedAt: seconds(-12),
        lastOutcome: 'Idle',
        lastError: null,
        failures: 0,
        nextRunAt: seconds(18),
      };
      return ok([job]);
    });
    this.on('GET', '/platform/lookups', () => ok(this.get('/platform/lookups')));
    this.on('GET', '/platform/lookups/{kind}', (m) =>
      this.found(this.get(`/platform/lookups/${m[1]}`)),
    );
    this.on('PUT', '/platform/lookups/{kind}/{code}', (m, r) => {
      const row = this.get<StructuralLookup[]>(`/platform/lookups/${m[1]}`)?.find(
        (x) => x.code === decodeURIComponent(m[2]),
      );
      if (!row) return notFound();
      Object.assign(row, r.body);
      const used = this.get<LookupItem[]>(`/lookups/${m[1]}`)?.find((x) => x.code === row.code);
      if (used) {
        Object.assign(used, {
          label: row.label,
          description: row.description,
          color: row.color,
          sortOrder: row.sortOrder,
          active: row.active,
        });
        if (row.gwp !== null) Object.assign(used, { gwp: row.gwp });
      }
      return ok(row);
    });
    this.on('POST', '/platform/lookups/refrigerants', (_, r) => {
      const body = r.body as CreateRefrigerantRequest;
      const code = body.code.replace(/[\s-]/g, '').toUpperCase();
      const rows = this.get<StructuralLookup[]>('/platform/lookups/refrigerants')!;
      if (rows.some((x) => x.code.toUpperCase() === code))
        return problem(409, `There is already a refrigerant '${code}'.`);
      const sortOrder = Math.max(...rows.map((x) => x.sortOrder)) + 10;
      const shared = { code, label: body.label, gwp: body.gwp, sortOrder, active: true };
      const row: StructuralLookup = { ...shared, description: null, color: null, required: false };
      rows.push(row);
      this.get<Refrigerant[]>('/lookups/refrigerants')!.push({
        ...shared,
        safetyClass: body.safetyClass ?? null,
      });
      return ok(row);
    });
  }

  // ---- Lists -------------------------------------------------------------------------------------

  private page<T extends object>(
    rows: T[],
    params: URLSearchParams,
    spec: {
      sorts: Record<string, (row: T) => unknown>;
      defaultSort: string;
      search: (row: T, term: string) => boolean;
      filters: Record<string, (row: T, value: string) => boolean>;
    },
  ): DemoResponse {
    const page = Number(params.get('page') ?? 1);
    const size = Number(params.get('size') ?? 25);
    if (!(page >= 1) || !(size >= 1 && size <= 100))
      return problem(400, 'page is from 1 and size 1–100.');
    const [key, direction] = (params.get('sort') || spec.defaultSort).split(':');
    const by = spec.sorts[key];
    if (!by || (direction && direction !== 'asc' && direction !== 'desc'))
      return problem(400, `Unknown sort '${params.get('sort')}'.`);
    const descending = direction ? direction === 'desc' : spec.defaultSort === `${key}:desc`;

    let result = rows;
    const term = lower(params.get('search')).trim();
    if (term) result = result.filter((row) => spec.search(row, term));
    for (const [name, test] of Object.entries(spec.filters)) {
      const value = params.get(name);
      if (value !== null && value !== '') result = result.filter((row) => test(row, value));
    }
    result = [...result].sort((a, b) => {
      const x = by(a);
      const y = by(b);
      // Rows without a value come last either way (docs/features.md, Paging, sorting and filters).
      if (x == null || x === '') return y == null || y === '' ? 0 : 1;
      if (y == null || y === '') return -1;
      const order =
        typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y));
      return descending ? -order : order;
    });
    return ok({
      items: result.slice((page - 1) * size, page * size),
      total: result.length,
      page,
      size,
    });
  }

  /** Gives an installer the name of the store they work for, if one. */
  private nameStore(row: Row): void {
    row['storeName'] =
      row['storeId'] == null ? null : this.storeOf(row['storeId'] as number).storeName;
  }

  /** The store a row belongs to; the demo's quotes and repairs predate stores and go to the first. */
  private storeOf(storeId: number | undefined): { storeId: number; storeName: string } {
    const stores = this.get<StoreDetail[]>('/admin/stores') ?? [];
    const store = stores.find((s) => s.id === storeId) ?? stores[0];
    return { storeId: store?.id ?? storeId ?? 1, storeName: store?.name ?? '' };
  }

  private quoteListItem(q: QuoteDetail): QuoteListItem & Row {
    return {
      ...this.storeOf((q as { storeId?: number }).storeId),
      id: q.id,
      number: q.number,
      version: q.version,
      revision: q.revision,
      clientId: q.clientId,
      clientName: q.clientName,
      clientCode: this.clients.find((c) => c.id === q.clientId)?.code ?? '',
      department: q.department,
      createdAt: q.createdAt,
      currentStatus: q.currentStatus,
      finalPrice: q.finalPrice,
    };
  }

  private repairListItem(r: RepairDetail): RepairListItem & Row {
    return {
      ...this.storeOf((r as { storeId?: number }).storeId),
      id: r.id,
      type: r.type,
      status: r.status,
      clientId: r.clientId,
      clientName: r.clientName,
      brand: r.brand,
      description: r.description,
      urgent: r.urgent,
      insertedAt: r.insertedAt,
      total: r.total,
    };
  }

  private installationListItem(i: ScheduledInstallation): InstallationListItem & Row {
    return {
      ...this.storeOf(i.storeId),
      id: i.id,
      quoteId: i.quoteId,
      quoteNumber: i.quoteNumber,
      clientName: i.clientName,
      city: i.city,
      date: i.date,
      slot: i.slot,
      halfDays: i.halfDays,
      hasReportPdf: i.hasReportPdf,
      installers: i.installers,
      status: i.status,
      statusReason: i.statusReason,
    };
  }

  private fgasRegister(params: URLSearchParams): DemoResponse {
    const rows = this.fgas.map((f): FGasRegisterItem & Row => {
      const quote = f.quoteId ? this.quotes.find((q) => q.id === f.quoteId) : undefined;
      const parent = quote ?? this.repairs.find((r) => r.id === f.repairId);
      return {
        ...f,
        ...this.storeOf((parent as { storeId?: number } | undefined)?.storeId),
        clientId: parent?.clientId ?? 0,
        clientName: parent?.clientName ?? '',
        reference: quote ? displayNumber(quote) : `#${f.repairId}`,
      };
    });
    return this.page(rows, params, {
      sorts: {
        recordedAt: (f) => f.recordedAt,
        client: (f) => f.clientName,
        gas: (f) => f.gasType.toUpperCase(),
        kilograms: (f) => f.kilogramsOfGas,
        co2: (f) => f.co2EquivalentTonnes,
        store: (f) => f.storeName,
      },
      defaultSort: 'recordedAt:desc',
      search: (f, t) =>
        [f.gasType, f.clientName, f.reference].some((value) => lower(value).includes(t)),
      filters: {
        from: (f, v) => Date.parse(f.recordedAt) >= Date.parse(v),
        to: (f, v) => Date.parse(f.recordedAt) < Date.parse(v),
        gasType: (f, v) => lower(f.gasType) === lower(v),
        type: (f, v) => f.type === v,
        technicianId: (f, v) => String(f.signature?.technicianId) === v,
        voided: (f, v) => String(!!f.void) === v,
        storeId: (f, v) => String(f.storeId) === v,
      },
    });
  }

  /** The register's kilograms per gas, over its filters except the gas, without the voided records. */
  private fgasTotals(params: URLSearchParams): FGasTotal[] {
    const recoveries = new Set(
      this.get<FGasRecordType[]>('/lookups/fgas-record-types')
        ?.filter((t) => t.movement === 'Recovery')
        .map((t) => t.code),
    );
    const filters = new URLSearchParams(params);
    for (const key of ['gasType', 'sort']) filters.delete(key);
    filters.set('voided', 'false');
    filters.set('size', '100');
    const totals = new Map<string, FGasTotal>();
    for (let page = 1, seen = 0, total = 1; seen < total; page++) {
      filters.set('page', String(page));
      const { items, total: all } = this.fgasRegister(filters)
        .body as PagedResult<FGasRegisterItem>;
      for (const f of items) {
        const gas = f.gasType.toUpperCase();
        const sum = totals.get(gas) ?? {
          gasType: gas,
          records: 0,
          kilograms: 0,
          refillKilograms: 0,
          recoveredKilograms: 0,
          co2EquivalentTonnes: null,
        };
        const recovered = recoveries.has(f.type);
        sum.records++;
        sum.kilograms += recovered ? 0 : f.kilogramsOfGas;
        sum.refillKilograms += f.type === 'TopUp' ? f.kilogramsOfGas : 0;
        sum.recoveredKilograms += recovered ? f.kilogramsOfGas : 0;
        if (f.co2EquivalentTonnes !== null) {
          sum.co2EquivalentTonnes =
            (sum.co2EquivalentTonnes ?? 0) + (recovered ? 0 : f.co2EquivalentTonnes);
        }
        totals.set(gas, sum);
      }
      seen += items.length;
      total = items.length ? all : 0;
    }
    return [...totals.values()].sort((a, b) => b.kilograms - a.kilograms);
  }

  /** The certificate an F-Gas record keeps: none once it has expired. */
  private validCertificate(holder?: {
    fGasCertificateNumber: string | null;
    fGasCertificateExpiresOn: string | null;
  }): string | null {
    const state = certificateState(
      holder?.fGasCertificateNumber,
      holder?.fGasCertificateExpiresOn,
      this.now(),
    );
    return state === 'missing' || state === 'expired' ? null : holder!.fGasCertificateNumber;
  }

  // ---- Screens that add up the data ---------------------------------------------------------------

  private me(): CurrentUser {
    const company = this.get<CompanyDetail>('/admin/company')!;
    const stores = this.get<StoreDetail[]>('/admin/stores') ?? [];
    return {
      email: DEMO_USER,
      role: 'Admin',
      isPlatformAdmin: true,
      tenantId: company.id,
      storeId: stores.length === 1 ? stores[0].id : null, // several and none selected: all of them
      tenants: [
        {
          id: company.id,
          name: company.name,
          role: 'Admin',
          stores: stores.map((s) => ({ id: s.id, name: s.name, city: s.city })),
        },
      ],
      modules: ['Erp', 'FGas'],
    };
  }

  /** Mirrors `DashboardService`. */
  /** The period and the quotes a sales report is about; null when the dates are not a period. */
  private salesScope(params: URLSearchParams) {
    const now = this.now().toISOString().slice(0, 10);
    const from = params.get('from') ?? (params.has('to') ? '' : addDays(now, -29));
    const to = params.get('to') ?? (params.has('from') ? '' : now);
    if (!validSalesRange(from, to)) return null;
    const matches = (key: string, value: unknown) =>
      !params.has(key) || params.get(key) === String(value);
    const quotes = this.quotes.filter(
      (q) =>
        matches('storeId', q.storeId) &&
        matches('operatorId', q.operatorId) &&
        matches('department', q.department) &&
        matches('sourceId', this.clients.find((c) => c.id === q.clientId)?.sourceId),
    );
    return { from, to, start: Date.parse(from), end: Date.parse(to) + 86_400_000, quotes };
  }

  /** The sales report by one dimension; the rules are `StatisticsService` in the API. */
  private salesBreakdown(params: URLSearchParams): DemoResponse {
    const scope = this.salesScope(params);
    if (!scope)
      return problem(400, 'Specify both dates, in order, for a period of at most 366 days.');
    const by = (params.get('by') ?? 'Agent') as SalesDimension;
    const countsUnits = by === 'Brand' || by === 'Unit' || by === 'Refrigerant';
    const quoteName = (q: QuoteDetail) =>
      ({
        Agent: q.operatorName,
        Store: this.storeOf(q.storeId).storeName,
        Department: q.department,
        Source: this.clients.find((c) => c.id === q.clientId)?.sourceDescription,
        PriceRange:
          PRICE_RANGES.filter((range) => q.finalPrice >= parseInt(range, 10)).at(-1) ??
          PRICE_RANGES[0],
      })[by as string];
    const unitName = (p: QuoteDetail['products'][number]) =>
      ({
        Brand: p.brand,
        Unit: `${p.brand} ${p.model}`,
        Refrigerant: this.products.find((x) => x.id === p.productId)?.refrigerantGas,
      })[by as string];

    const rows = new Map<string | null, SalesBreakdown['rows'][number]>();
    for (const q of scope.quotes) {
      const created = Date.parse(q.createdAt);
      if (created < scope.start || created >= scope.end) continue;
      const won = q.statusEvents.some(
        (e) => e.status === 'Confirmed' && Date.parse(e.occurredAt) < scope.end,
      );
      const lines = countsUnits
        ? q.products
            .filter((p) => by !== 'Refrigerant' || p.role === 'ExternalUnit')
            .map((p) => ({
              name: unitName(p),
              count: p.quantity,
              value: p.discountedPrice * p.quantity,
            }))
        : (by === 'Incentive' && q.incentives.length
            ? q.incentives.map((i) => i.label)
            : [quoteName(q)]
          ).map((name) => ({ name, count: 1, value: q.finalPrice }));
      for (const line of lines) {
        const name = line.name || null;
        const row = rows.get(name) ?? {
          name,
          issuedCount: 0,
          issuedValue: 0,
          confirmedCount: 0,
          confirmedValue: 0,
        };
        rows.set(name, row);
        row.issuedCount += line.count;
        row.issuedValue += line.value;
        row.confirmedCount += won ? line.count : 0;
        row.confirmedValue += won ? line.value : 0;
      }
    }
    const sorted = [...rows.values()].sort(
      (a, b) =>
        (by === 'PriceRange' ? parseInt(a.name!, 10) - parseInt(b.name!, 10) : 0) ||
        b.confirmedValue - a.confirmedValue ||
        b.issuedValue - a.issuedValue ||
        lower(a.name).localeCompare(lower(b.name)),
    );
    return ok({
      by,
      countsUnits,
      rows: sorted.slice(0, 50),
      hasMore: sorted.length > 50,
    } satisfies SalesBreakdown);
  }

  /** How the work goes; the rules are `OperationsStatisticsService` in the API. */
  private operations(params: URLSearchParams): DemoResponse {
    const scope = this.salesScope(
      new URLSearchParams([...params].filter(([key]) => ['from', 'to', 'storeId'].includes(key))),
    );
    if (!scope)
      return problem(400, 'Specify both dates, in order, for a period of at most 366 days.');
    const { from, to, start, end } = scope;
    const within = (at: number) => at >= start && at < end;
    const inStore = (x: { storeId?: number }) =>
      !params.has('storeId') || params.get('storeId') === String(x.storeId);
    const day = (iso: string) => Date.parse(iso.slice(0, 10));

    const waits = scope.quotes.flatMap((q) => {
      const first = this.installations
        .filter((i) => i.quoteId === q.id && i.status !== 'NotDone')
        .map((i) => day(i.date))
        .sort((a, b) => a - b)[0];
      const yes = q.statusEvents
        .filter((e) => e.status === 'Confirmed')
        .map((e) => day(e.occurredAt))
        .sort((a, b) => a - b)[0];
      return first === undefined || yes === undefined || !within(first)
        ? []
        : [Math.max(0, (first - yes) / 86_400_000)];
    });

    const over = this.closedRepairStatuses();
    const repairs = (['Repair', 'Revision'] as const).map((type) => {
      const all = this.repairs.filter((r) => r.type === type && inStore(r));
      const days = all
        .filter((r) => over.includes(r.status))
        .flatMap((r) => {
          const events = [...r.statusEvents].sort((a, b) =>
            a.occurredAt.localeCompare(b.occurredAt),
          );
          const closed = events[events.map((e) => over.includes(e.status)).lastIndexOf(false) + 1];
          return closed && within(Date.parse(closed.occurredAt))
            ? [Math.max(0, (Date.parse(closed.occurredAt) - Date.parse(r.insertedAt)) / 86_400_000)]
            : [];
        });
      return {
        type,
        openedCount: all.filter((r) => within(Date.parse(r.insertedAt))).length,
        closedCount: days.length,
        medianDays: median(days),
        within7Days: days.filter((d) => d <= 7).length,
      };
    });

    const jobs = this.appointments().filter(
      (a) => a.type !== 'Block' && inStore(a) && within(day([...daysOf(a)].at(-1)!.day)),
    );
    const count = (status: string) => jobs.filter((a) => a.status === status).length;
    return ok({
      from,
      to,
      repairs,
      installations: {
        count: waits.length,
        medianDays: median(waits),
        within30Days: waits.filter((d) => d <= 30).length,
      },
      jobs: {
        done: count('Done'),
        notDone: count('NotDone'),
        open: jobs.length - count('Done') - count('NotDone'),
      },
      crews: this.crewUse(from, to, params.get('storeId')),
    } satisfies Operations);
  }

  /** How much of the crews' time goes to jobs, in half-days numbered from 1970; `OperationsStatisticsService` in the API. */
  private crewUse(from: string, to: string, storeId: string | null): CrewUse[] {
    const dayOf = (iso: string) => Date.parse(iso.slice(0, 10)) / 86_400_000;
    const halves = (time: PlannedTime) =>
      daysOf(time).flatMap(({ day: date, slot }) => {
        const morning = dayOf(date) * 2;
        return [
          ...(slot === 'Morning' || slot === 'FullDay' ? [morning] : []),
          ...(slot === 'Afternoon' || slot === 'FullDay' ? [morning + 1] : []),
        ];
      });
    const [first, last] = [dayOf(from), dayOf(to)];
    const working: number[] = [];
    for (let date = first; date <= last; date++) {
      if (![0, 6].includes(new Date(date * 86_400_000).getUTCDay()))
        working.push(date * 2, date * 2 + 1);
    }
    const off = this.offBetween(from, to);
    const booked = this.appointments().filter((a) => a.status !== 'NotDone');

    const crews = new Map<string, CrewUse>();
    const installers = (this.reference['installers'] as unknown as Installer[]).filter(
      (i) => i.active && (storeId === null || i.storeId === null || String(i.storeId) === storeId),
    );
    for (const { id, crew, storeId: store, storeName } of installers) {
      const theirs = booked.filter((a) => a.installers.some((x) => x.id === id));
      const taken = new Set([
        ...off
          .filter((d) => d.installerId === null || d.installerId === id)
          .flatMap((d) => halves(timeOff(d))),
        ...theirs.filter((a) => a.type === 'Block').flatMap(halves),
      ]);
      const available = new Set(working.filter((half) => !taken.has(half)));
      const jobs = theirs.filter((a) => a.type !== 'Block');
      const work = new Set(jobs.flatMap(halves));
      for (const visit of jobs.filter((a) => a.slot === null)) {
        const morning = dayOf(visit.date) * 2;
        const free = [morning, morning + 1].filter((half) => !work.has(half));
        const half = free.find((x) => available.has(x)) ?? free[0];
        if (half !== undefined) work.add(half);
      }
      const inPeriod = [...work].filter((half) => half >= first * 2 && half <= last * 2 + 1);
      const onThem = inPeriod.filter((half) => available.has(half)).length;

      const key = `${crew}@${store}`;
      const row = crews.get(key) ?? {
        crew,
        storeId: store,
        storeName,
        installers: 0,
        availableHalfDays: 0,
        bookedHalfDays: 0,
        extraHalfDays: 0,
      };
      crews.set(key, row);
      row.installers++;
      row.availableHalfDays += available.size;
      row.bookedHalfDays += onThem;
      row.extraHalfDays += inPeriod.length - onThem;
    }
    return [...crews.values()].sort(
      (a, b) =>
        (a.crew ?? Infinity) - (b.crew ?? Infinity) ||
        lower(a.storeName).localeCompare(lower(b.storeName)),
    );
  }

  private statistics(params: URLSearchParams): DemoResponse {
    const scope = this.salesScope(params);
    if (!scope)
      return problem(400, 'Specify both dates, in order, for a period of at most 366 days.');
    const { from, to, start, end, quotes } = scope;
    const months: StatisticsMonth[] = [];
    let cursor = new Date(from.slice(0, 7) + '-01T00:00:00Z');
    while (cursor.getTime() < end) {
      months.push({
        year: cursor.getUTCFullYear(),
        month: cursor.getUTCMonth() + 1,
        issuedCount: 0,
        issuedValue: 0,
        confirmedCount: 0,
        confirmedValue: 0,
      });
      cursor.setUTCMonth(cursor.getUTCMonth() + 1);
    }
    // From the Monday on or before the first day.
    const weekOf = (time: number) => Math.floor((time / 86_400_000 + 3) / 7);
    const weeks: StatisticsWeek[] = [];
    for (let week = weekOf(start); week <= weekOf(end - 1); week++) {
      weeks.push({
        monday: new Date((week * 7 - 3) * 86_400_000).toISOString().slice(0, 10),
        issuedCount: 0,
        purchaseCount: 0,
      });
    }
    const result: Statistics = {
      from,
      to,
      issuedCount: 0,
      issuedValue: 0,
      cohortConfirmedCount: 0,
      cohortConfirmedValue: 0,
      purchaseCount: 0,
      purchaseValue: 0,
      purchaseUnitsValue: 0,
      purchaseInstallationValue: 0,
      months,
      weeks,
      cycle: this.salesCycle(quotes, start, end),
    };
    for (const q of quotes) {
      const firstConfirm = Math.min(
        ...q.statusEvents
          .filter((e) => e.status === 'Confirmed')
          .map((e) => Date.parse(e.occurredAt)),
      );
      if (firstConfirm >= start && firstConfirm < end) {
        result.purchaseCount++;
        result.purchaseValue += q.finalPrice;
        result.purchaseUnitsValue += q.machinesPrice;
        result.purchaseInstallationValue += q.installationPrice;
        weeks[weekOf(firstConfirm) - weekOf(start)].purchaseCount++;
      }
      const created = new Date(q.createdAt);
      if (created.getTime() < start || created.getTime() >= end) continue;
      const month = months.find(
        (m) => m.year === created.getUTCFullYear() && m.month === created.getUTCMonth() + 1,
      );
      if (!month) continue;
      month.issuedCount++;
      weeks[weekOf(created.getTime()) - weekOf(start)].issuedCount++;
      month.issuedValue += q.finalPrice;
      result.issuedCount++;
      result.issuedValue += q.finalPrice;
      if (firstConfirm < end) {
        month.confirmedCount++;
        month.confirmedValue += q.finalPrice;
        result.cohortConfirmedCount++;
        result.cohortConfirmedValue += q.finalPrice;
      }
    }
    result.purchaseUnitsValue = Math.round(result.purchaseUnitsValue * 100) / 100;
    result.purchaseInstallationValue = Math.round(result.purchaseInstallationValue * 100) / 100;
    return ok(result);
  }

  /** How quotes are won; the rules are `StatisticsService` in the API. */
  private salesCycle(quotes: QuoteDetail[], start: number, end: number): SalesCycle {
    const at = (q: QuoteDetail, status: string) =>
      q.statusEvents.filter((e) => e.status === status).map((e) => Date.parse(e.occurredAt));
    const created = (q: QuoteDetail) => Date.parse(q.createdAt);
    const within = (time: number) => time >= start && time < end;
    const won = this.yeses(quotes, start, end);
    const round = (value: number) => Math.round(value * 10) / 10;

    const recalled = quotes.filter(
      (q) => within(created(q)) && at(q, 'Recalled').some((r) => r < end && firstYes(q) >= r),
    );
    const open = quotes.filter((q) => this.stillOpen(q));
    const today = Date.parse(day(this.now().toISOString()));
    const ages = [
      [0, 7],
      [8, 30],
      [31, 90],
      [91, null],
    ] as const;
    const ageOf = (q: QuoteDetail) =>
      ages.findIndex(([, to]) => to === null || created(q) >= today - to * 86_400_000);
    return {
      closedCount: won.length,
      medianDays: median(won.map((w) => w.days)),
      closedWithin7Days: won.filter((w) => w.days <= 7).length,
      closedWithin30Days: won.filter((w) => w.days <= 30).length,
      averageRemakes: won.length
        ? round(won.reduce((sum, w) => sum + w.remakes, 0) / won.length)
        : null,
      recalledCount: recalled.length,
      recalledConfirmedCount: recalled.filter((q) => firstYes(q) < end).length,
      open: ages.map(([fromDays, toDays], i) => {
        const found = open.filter((q) => ageOf(q) === i);
        return {
          fromDays,
          toDays,
          count: found.length,
          value: found.reduce((sum, q) => sum + q.finalPrice, 0),
        };
      }),
    };
  }

  /** The first yes of each quote number in the period: which quote got it, when, how long after the first one. */
  private yeses(quotes: QuoteDetail[], start: number, end: number) {
    const numbers = new Map(
      quotes
        .filter((q) => firstYes(q) >= start && firstYes(q) < end)
        .map((q) => [`${q.storeId}/${q.number}`, q]),
    );
    return [...numbers.values()].flatMap((q) => {
      const same = this.quotes.filter((o) => o.number === q.number && this.sameStore(o, q));
      const quote = same
        .filter((o) => quotes.includes(o))
        .reduce((a, b) => (firstYes(b) < firstYes(a) ? b : a));
      const at = firstYes(quote);
      if (Math.min(...same.map(firstYes)) < start) return [];
      const made = same.map((o) => Date.parse(o.createdAt));
      return [
        {
          quote,
          at,
          days: Math.max(0, (at - Math.min(...made)) / 86_400_000),
          remakes: Math.max(0, made.filter((m) => m <= at).length - 1),
        },
      ];
    });
  }

  /** The records of a period; the rules are `StatisticsService.GetFunFactsAsync` in the API. */
  private funFacts(params: URLSearchParams): DemoResponse {
    const scope = this.salesScope(params);
    if (!scope)
      return problem(400, 'Specify both dates, in order, for a period of at most 366 days.');
    const { from, to, start, end, quotes } = scope;
    const yeses = this.yeses(quotes, start, end).sort((a, b) => a.at - b.at);
    const best = <T>(all: T[], value: (item: T) => number) =>
      all.length ? all.reduce((a, b) => (value(b) > value(a) ? b : a)) : null;

    const byDay = new Map<string, { date: string; count: number; value: number }>();
    for (const { at, quote } of yeses) {
      const date = new Date(at).toISOString().slice(0, 10);
      const found = byDay.get(date) ?? { date, count: 0, value: 0 };
      byDay.set(date, { date, count: found.count + 1, value: found.value + quote.finalPrice });
    }
    const days = [...byDay.values()];
    const weekdayOf = (date: string) => new Date(date).getUTCDay();
    const weekdays = [...new Set(days.map((d) => weekdayOf(d.date)))].map((weekday) => ({
      day: WEEKDAYS[weekday],
      count: days.filter((d) => weekdayOf(d.date) === weekday).reduce((sum, d) => sum + d.count, 0),
      total: yeses.length,
    }));

    // A weekend without a yes does not end a streak.
    const next = (date: string): string => {
      const after = addDays(date, 1);
      return byDay.has(after) || (weekdayOf(after) !== 0 && weekdayOf(after) !== 6)
        ? after
        : next(after);
    };
    const streaks: { from: string; to: string; days: number }[] = [];
    for (const { date } of days) {
      const last = streaks.at(-1);
      if (last && next(last.to) === date)
        streaks[streaks.length - 1] = { ...last, to: date, days: last.days + 1 };
      else streaks.push({ from: date, to: date, days: 1 });
    }

    const outdoor = (of: QuoteDetail[]) =>
      of.flatMap((q) =>
        q.products
          .filter((p) => p.role === 'ExternalUnit')
          .map((p) => ({
            quantity: p.quantity,
            product: this.products.find((x) => x.id === p.productId),
          })),
      );
    const pieces = (units: { quantity: number }[]) => units.reduce((sum, u) => sum + u.quantity, 0);
    const until = Math.min(end, Date.parse(addDays(this.now().toISOString().slice(0, 10), 1)));
    const installed = outdoor(
      quotes.filter((q) => {
        const first = Math.min(
          ...this.installations
            .filter((i) => i.quoteId === q.id && i.status !== 'NotDone')
            .map((i) => Date.parse(i.date.slice(0, 10))),
        );
        return first >= start && first < until;
      }),
    ).filter((u) => u.product?.maxBtu);
    const gwp = new Map(
      (this.get<Refrigerant[]>('/lookups/refrigerants') ?? []).map((r) => [r.code, r.gwp]),
    );
    const sold = outdoor(yeses.map((y) => y.quote)).filter((u) =>
      gwp.has(u.product?.refrigerantGas ?? ''),
    );

    const streak = best(streaks, (s) => s.days);
    const fastest = best(
      yeses.filter((y) => y.days > 0),
      (y) => -y.days,
    );
    const remade = best(yeses, (y) => y.remakes);
    return ok({
      from,
      to,
      installed: installed.length
        ? {
            btu: installed.reduce((sum, u) => sum + u.product!.maxBtu! * u.quantity, 0),
            units: pieces(installed),
          }
        : null,
      favouriteWeekday: yeses.length < 5 ? null : best(weekdays, (d) => d.count),
      recordDay: best(days, (d) => d.value),
      longestStreak: streak && streak.days > 1 ? streak : null,
      fastestYes: fastest && {
        quoteId: fastest.quote.id,
        reference: displayNumber(fastest.quote),
        hours: Math.round(fastest.days * 240) / 10,
      },
      mostRemade:
        remade && remade.remakes > 1
          ? {
              quoteId: remade.quote.id,
              reference: displayNumber(remade.quote),
              remakes: remade.remakes,
            }
          : null,
      lowGwpShare: sold.length
        ? pieces(sold.filter((u) => gwp.get(u.product!.refrigerantGas!)! < 750)) / pieces(sold)
        : null,
    } satisfies FunFacts);
  }

  /** Whether a client can still say yes to it: not confirmed, not replaced, nor won with another of its number. */
  private stillOpen(q: QuoteDetail): boolean {
    return (
      q.currentStatus !== 'Confirmed' &&
      !this.quotes.some(
        (o) =>
          o.number === q.number &&
          this.sameStore(o, q) &&
          (o.currentStatus === 'Confirmed' || (o.version === q.version && o.revision > q.revision)),
      )
    );
  }

  private dashboard(weekStart: string | null, today: string | null): Dashboard {
    const now = this.now();
    const dueBy = day(today) || toLocalDateIso(now);
    const due = this.quotes
      .flatMap((q) => q.followUps.filter((f) => isDue(f, dueBy, true)).map((f) => ({ q, f })))
      .sort((a, b) => a.f.dueDate.localeCompare(b.f.dueDate));
    const overdue = due.filter(({ f }) => day(f.dueDate) < dueBy).length;
    const from = day(weekStart) || mondayOf(now);
    const to = addDays(from, 7);
    const count = (status: QuoteStatus) =>
      this.quotes.filter((q) => q.currentStatus === status).length;
    const since = new Date(now.getTime() - 30 * 86_400_000).toISOString();
    const statuses = this.get<RepairStatusLookup[]>('/lookups/repair-statuses') ?? [];
    const open = statuses
      .filter((s) => s.active !== false && !s.isTerminal)
      .sort((a, b) => a.sortOrder - b.sortOrder);
    const terminal = new Set(statuses.filter((s) => s.isTerminal).map((s) => s.code));
    const slotOrder = new Map(
      (this.get<LookupItem[]>('/lookups/day-slots') ?? []).map((s) => [s.code, s.sortOrder]),
    );

    const quoteActivity: ActivityItem[] = this.quotes.flatMap((q) =>
      q.statusEvents.map((e) => ({
        kind: 'Quote' as const,
        entityId: q.id,
        reference: displayNumber(q),
        clientName: q.clientName,
        status: e.status,
        occurredAt: e.occurredAt,
        changedBy: e.changedBy,
      })),
    );
    const repairActivity: ActivityItem[] = [
      ...this.repairs.map((r) => ({
        kind: 'Repair' as const,
        entityId: r.id,
        reference: `#${r.id}`,
        clientName: r.clientName,
        status: r.status,
        occurredAt: r.insertedAt,
        changedBy: null,
      })),
      ...this.repairEvents,
    ];

    return {
      weekStart: `${from}T00:00:00Z`,
      quotes: {
        awaitingSurvey: count('Draft'),
        awaitingRecall: count('SurveyDone'),
        awaitingConfirmation: count('Recalled'),
        confirmedLast30Days: this.quotes.filter((q) =>
          q.statusEvents.some((e) => e.status === 'Confirmed' && e.occurredAt >= since),
        ).length,
        oldestOpen: this.quotes
          .filter((q) => q.currentStatus !== 'Confirmed')
          .sort((a, b) => a.createdAt.localeCompare(b.createdAt))
          .slice(0, 5)
          .map((q) => this.quoteListItem(q)),
      },
      openRepairsByStatus: open.map((s) => ({
        status: s.code,
        count: this.repairs.filter((r) => r.status === s.code).length,
      })),
      urgentOpenRepairs: this.repairs.filter((r) => r.urgent && !terminal.has(r.status)).length,
      weekInstallations: this.installations
        .filter((i) => daysOf(i).some((d) => d.day >= from && d.day < to))
        .sort(
          (a, b) =>
            a.date.localeCompare(b.date) ||
            (slotOrder.get(a.slot) ?? 0) - (slotOrder.get(b.slot) ?? 0),
        )
        .map((i) => ({
          id: i.id,
          quoteId: i.quoteId,
          quoteNumber: i.quoteNumber,
          clientName: i.clientName,
          city: i.city,
          date: i.date,
          slot: i.slot,
          halfDays: i.halfDays,
          installers: i.installers.map((x) => x.name).sort(),
          status: i.status,
        })),
      today: this.todayBoard(slotOrder),
      recentActivity: [...quoteActivity, ...repairActivity]
        .sort((a, b) => b.occurredAt.localeCompare(a.occurredAt))
        .slice(0, 10),
      erpExportsFailed: 0,
      followUps: {
        overdue,
        today: due.length - overdue,
        items: due.slice(0, 8).map(({ q, f }) => {
          const client = this.clients.find((c) => c.id === q.clientId);
          return {
            id: f.id,
            quoteId: q.id,
            quoteNumber: displayNumber(q),
            clientName: q.clientName,
            clientPhone: client?.mobile || client?.phone || null,
            dueDate: f.dueDate,
            note: f.note,
          };
        }),
      },
    };
  }

  private search(term: string, limit: number) {
    const t = term.trim().toLowerCase();
    const n = Math.min(Math.max(limit || 5, 1), 10);
    const group = <T>(rows: T[]) => ({ items: rows.slice(0, n), hasMore: rows.length > n });
    if (!t) return { clients: group([]), quotes: group([]), repairs: group([]) };
    return {
      clients: group(
        this.clients
          .filter((c) =>
            [c.fullName, c.code, c.phone, c.mobile, ...this.formerCodesOf(c.id)].some((v) =>
              lower(v).includes(t),
            ),
          )
          .map((c) => ({
            id: c.id,
            fullName: c.fullName,
            code: c.code,
            city: c.city ?? null,
            phone: c.phone ?? null,
          })),
      ),
      quotes: group(
        this.quotes
          .filter((q) => String(q.number).startsWith(t) || lower(q.clientName).includes(t))
          .map((q) => ({
            id: q.id,
            number: q.number,
            version: q.version,
            revision: q.revision,
            clientName: q.clientName,
            status: q.currentStatus,
            createdAt: q.createdAt,
          })),
      ),
      repairs: group(
        this.repairs
          .filter(
            (r) =>
              String(r.id) === t ||
              [r.clientName, r.brand, r.description].some((v) => lower(v).includes(t)),
          )
          .map((r) => ({
            id: r.id,
            type: r.type,
            status: r.status,
            clientName: r.clientName,
            description: r.description,
            insertedAt: r.insertedAt,
          })),
      ),
    };
  }

  /** Mirrors `ClientOverviewService`. */
  private clientOverview(id: number): ClientOverview | undefined {
    const client = this.clients.find((c) => c.id === id);
    if (!client) return undefined;
    const quotes = this.quotes.filter((q) => q.clientId === id);
    const repairs = this.repairs.filter((r) => r.clientId === id);
    const installations = this.installations.filter((i) => quotes.some((q) => q.id === i.quoteId));
    const numberOf = (quoteId: number) => displayNumber(quotes.find((q) => q.id === quoteId)!);
    const newest = <T>(rows: T[], date: (row: T) => string) => ({
      items: [...rows].sort((a, b) => date(b).localeCompare(date(a))).slice(0, 50),
      total: rows.length,
    });

    const appointments: ClientAppointment[] = [
      ...installations.map((i) => ({
        kind: 'Installation' as const,
        recordId: i.id,
        reference: i.quoteNumber,
        date: i.date,
        slot: i.slot,
        halfDays: i.halfDays,
        installers: i.installers.map((x) => x.name).sort(),
        notes: i.notes ?? null,
        status: i.status,
        statusReason: i.statusReason,
      })),
      ...repairs.flatMap((r) =>
        r.scheduleEntries.map((e) => ({
          kind: 'RepairVisit' as const,
          recordId: r.id,
          reference: `#${r.id}`,
          date: e.date,
          slot: e.slot,
          halfDays: null,
          installers: e.installerName ? [e.installerName] : [],
          notes: e.notes ?? null,
          status: e.status,
          statusReason: e.statusReason,
        })),
      ),
    ];
    const fgas: ClientFGasRecord[] = this.fgas
      .filter(
        (f) => quotes.some((q) => q.id === f.quoteId) || repairs.some((r) => r.id === f.repairId),
      )
      .map((f) => ({ ...f, reference: f.quoteId ? numberOf(f.quoteId) : `#${f.repairId}` }));
    const documents: ClientDocument[] = [
      ...quotes
        .filter((q) => q.hasPdf)
        .map((q) => ({
          kind: 'QuotePdf' as const,
          recordId: q.id,
          attachmentId: null,
          reference: displayNumber(q),
          fileName: null,
          date: q.createdAt,
        })),
      ...quotes.flatMap((q) =>
        q.attachments.map((a) => ({
          kind: 'QuoteAttachment' as const,
          recordId: q.id,
          attachmentId: a.id,
          reference: displayNumber(q),
          fileName: a.fileName,
          date: a.uploadedAt,
        })),
      ),
      ...installations
        .filter((i) => i.hasReportPdf)
        .map((i) => ({
          kind: 'InstallationPdf' as const,
          recordId: i.id,
          attachmentId: null,
          reference: i.quoteNumber,
          fileName: null,
          date: i.date,
        })),
      ...repairs
        .filter((r) => r.hasPdf)
        .map((r) => ({
          kind: 'RepairPdf' as const,
          recordId: r.id,
          attachmentId: null,
          reference: `#${r.id}`,
          fileName: null,
          date: r.insertedAt,
        })),
    ];
    return {
      client,
      formerCodes: this.formerCodesOf(id),
      referredByClientName:
        this.clients.find((c) => c.id === client.referredByClientId)?.fullName ?? null,
      quotes: newest(
        quotes.map((q) => this.quoteListItem(q)),
        (q) => q.createdAt,
      ),
      appointments: newest(appointments, (a) => a.date),
      repairs: newest(
        repairs.map((r) => this.repairListItem(r)),
        (r) => r.insertedAt,
      ),
      fGasRecords: newest(fgas, (f) => f.recordedAt),
      documents: newest(documents, (d) => d.date),
    };
  }

  private clientExport(id: number): DemoResponse {
    const client = this.clients.find((c) => c.id === id);
    if (!client) return notFound();
    const quotes = this.quotes.filter((q) => q.clientId === id);
    const repairs = this.repairs.filter((r) => r.clientId === id);
    const body: ClientDataExport = {
      exportedAt: this.now().toISOString(),
      exportedBy: DEMO_USER,
      client,
      formerCodes: this.formerCodesOf(id),
      referredByClientCode:
        this.clients.find((c) => c.id === client.referredByClientId)?.code ?? null,
      quotes,
      erpOrders: [],
      repairs,
      installations: this.installations.filter((i) => quotes.some((q) => q.id === i.quoteId)),
      fGasRecords: this.fgas.filter(
        (f) => quotes.some((q) => q.id === f.quoteId) || repairs.some((r) => r.id === f.repairId),
      ),
    };
    this.log('Client', id, 'Exported');
    return ok(body);
  }

  /** A product's prices over time, newest first: until one is edited here, what the demo invents for last year. */
  private pricesOf(product: Row): ProductPrice[] {
    let prices = this.productPrices.get(product.id);
    if (!prices) {
      const now = pricesIn(product, DEMO_NAME, this.now().toISOString());
      const setOn = addDays(day(now.validFrom), -80);
      prices =
        product.id >= FIRST_NEW_ID
          ? [now]
          : [
              { ...now, validFrom: `${setOn}T08:30:00Z` },
              {
                ...now,
                validFrom: `${addDays(setOn, -300)}T08:30:00Z`,
                price: Math.round(now.price * 0.95),
                changedBy: null,
              },
            ];
      this.productPrices.set(product.id, prices);
    }
    return prices;
  }

  /** Dates a change of a product's prices, as the API does; other changes leave its history alone. */
  private datePrices(before: Row, after: Row): void {
    const history = this.pricesOf(before);
    const now = pricesIn({ ...before, ...after }, DEMO_NAME, this.now().toISOString());
    if (PRICE_FIELDS.some((field) => now[field] !== history[0][field])) {
      this.productPrices.set(before.id, [now, ...history]);
    }
  }

  /** Completes a saved product as the API answers it, and offers it to the quote wizard. */
  private offerProduct(row: Row): void {
    const list = this.reference['price-lists'].find((l) => l.id === row['priceListId']);
    row['priceList'] = list?.['description'] ?? '';
    row['hasPhoto'] ??= false;
    const discountTiers = ((list?.['discountTiers'] as number[] | undefined) ?? []).map(
      (percentage, i) => ({ tierOrder: i + 1, percentage }),
    );
    const offered = this.products.find((p) => p.id === row.id);
    if (offered) Object.assign(offered, row, { discountTiers });
    else this.products.push({ ...row, discountTiers } as unknown as Product);
  }

  private productLookup(params: URLSearchParams): Product[] {
    const ids = params.getAll('ids').map(Number);
    if (ids.length) return this.products.filter((p) => ids.includes(p.id));
    const within = params.getAll('within').map(Number);
    const category = params.get('category');
    const words = lower(params.get('search')).split(/\s+/).filter(Boolean);
    const limit = Math.min(Math.max(Number(params.get('limit') ?? 50) || 50, 1), 200);
    return this.products
      .filter(
        (p) =>
          p.active &&
          (!category || p.category === category) &&
          (!within.length || within.includes(p.id)),
      )
      .filter((p) =>
        words.every((w) => [p.brand, p.model, p.ean].some((v) => lower(v).includes(w))),
      )
      .sort((a, b) => a.brand.localeCompare(b.brand) || a.model.localeCompare(b.model))
      .slice(0, limit);
  }

  private unitMatrices(): UnitMatrixListItem[] {
    return this.get<UnitMatrixListItem[]>('/admin/unit-matrices') ?? [];
  }

  private unitMatrix(outdoorId: number): UnitMatrix {
    return (
      this.get<UnitMatrix>(`/lookups/products/${outdoorId}/matrix`) ?? {
        maxIndoorUnits: null,
        source: null,
        indoorUnits: [],
        combinations: [],
      }
    );
  }

  private saveUnitMatrix(outdoor: Product, body: UpdateUnitMatrixRequest): UnitMatrix {
    const named = (p: Product) => ({
      productId: p.id,
      brand: p.brand,
      model: p.model,
      active: p.active,
    });
    const matrix: UnitMatrix = {
      maxIndoorUnits: body.maxIndoorUnits ?? null,
      source: body.source ?? null,
      combinations: body.combinations,
      indoorUnits: body.indoorUnits.flatMap(({ productId, size }) => {
        const unit = this.products.find((p) => p.id === productId);
        return unit ? [{ ...named(unit), size: size ?? null }] : [];
      }),
    };
    const listed: UnitMatrixListItem = {
      ...named(outdoor),
      maxIndoorUnits: body.maxIndoorUnits ?? null,
      source: body.source ?? null,
      indoorUnits: matrix.indoorUnits.length,
      combinations: matrix.combinations.length,
      updatedAt: this.now().toISOString(),
      updatedBy: DEMO_NAME,
    };
    const others = this.unitMatrices().filter((x) => x.productId !== outdoor.id);
    this.log(
      'OutdoorUnitMatrix',
      outdoor.id,
      others.length === this.unitMatrices().length ? 'Created' : 'Updated',
    );
    this.responses.set(
      '/admin/unit-matrices',
      [...others, listed].sort((a, b) =>
        `${a.brand} ${a.model}`.localeCompare(`${b.brand} ${b.model}`),
      ),
    );
    this.responses.set(`/lookups/products/${outdoor.id}/matrix`, matrix);
    return matrix;
  }

  /** The API's 400 for units the outdoor one's matrix does not allow; null when it does. */
  private unitsRefused(
    lines: readonly { productId?: number | null; role: string; quantity: number }[],
  ): DemoResponse | null {
    const outdoor = lines.find((l) => l.role === 'ExternalUnit');
    const name = (id?: number | null) =>
      this.products
        .filter((p) => p.id === id)
        .map((p) => `${p.brand} ${p.model}`)
        .join();
    const refused =
      outdoor?.productId &&
      matrixProblem(
        this.unitMatrix(outdoor.productId),
        outdoor.quantity,
        lines
          .filter((l) => l.role === 'InternalUnit')
          .map((l) => ({ productId: l.productId!, name: name(l.productId), quantity: l.quantity })),
      );
    if (!refused) return null;
    const { units, max, count, sizes } = refused.detail;
    const what = {
      notListed: `does not take these indoor units: ${units}`,
      tooManyUnits: `takes at most ${max} indoor unit(s) each, not ${count} on ${outdoor.quantity}`,
      sizesTogether: `does not take indoor units of these sizes together: ${sizes}`,
    }[refused.warning];
    return problem(400, `${name(outdoor.productId)} ${what}.`);
  }

  private currentBranding(): PortalBranding {
    const portal = this.get<PortalBranding>('/branding/current')!;
    const company = this.get<CompanyBranding>('/admin/branding');
    if (!company?.customized) return portal;
    return {
      ...portal,
      primarySeed: company.primarySeed,
      tertiarySeed: company.tertiarySeed,
      neutralSeed: company.neutralSeed,
      portalTitle: company.portalTitle,
      logoUrl: company.logoUrl,
      logoDarkUrl: company.logoDarkUrl,
      faviconUrl: company.faviconUrl,
      company: true,
    };
  }

  // ---- Writes ----------------------------------------------------------------------------------

  private formerCodesOf(clientId: number): string[] {
    return this.formerCodes.filter((c) => c.clientId === clientId).map((c) => c.code);
  }

  /** Mirrors `ClientMergeService.ListDuplicatesAsync`. */
  private clientDuplicates(): ClientDuplicate[] {
    return [...this.clients]
      .sort((a, b) => a.id - b.id)
      .flatMap((first) =>
        this.clientMatches({
          taxCode: first.taxCode,
          phone: first.phone,
          mobile: first.mobile,
          email: first.email,
          exceptId: first.id,
        })
          .filter(
            (match) =>
              match.id > first.id && !this.distinctClients.has(pairKey(first.id, match.id)),
          )
          .map((match): ClientDuplicate => ({
            first,
            second: this.clients.find((c) => c.id === match.id)!,
            same: match.same,
            strong: match.strong,
          })),
      )
      .filter((pair) => !differentTaxCodes(pair.first, pair.second))
      .sort(
        (a, b) =>
          Number(b.strong) - Number(a.strong) ||
          b.same.length - a.same.length ||
          a.first.fullName.localeCompare(b.first.fullName),
      );
  }

  private mergePreview(keepId: number, removeId: number): ClientMergePreview | undefined {
    const side = (id: number): ClientMergeSide | undefined => {
      const client = this.clients.find((c) => c.id === id);
      return (
        client && {
          client,
          referredByName:
            this.clients.find((c) => c.id === client.referredByClientId)?.fullName ?? null,
          quotes: this.quotes.filter((q) => q.clientId === id).length,
          repairs: this.repairs.filter((r) => r.clientId === id).length,
          referred: this.clients.filter((c) => c.referredByClientId === id).length,
        }
      );
    };
    const [keep, remove] = [side(keepId), side(removeId)];
    if (!keep || !remove || keepId === removeId) return undefined;
    return {
      keep,
      remove,
      obstacles: differentTaxCodes(keep.client, remove.client) ? ['DifferentTaxCodes'] : [],
    };
  }

  /** Mirrors `ClientMergeService.MergeAsync`. */
  private mergeClients(keepId: number, body: MergeClientsRequest): DemoResponse {
    const preview = this.mergePreview(keepId, body.removeId);
    if (!preview) return notFound();
    if (preview.obstacles.length)
      return problem(
        400,
        'The two clients have different tax codes, so they are not the same customer.',
      );
    const [kept, gone] = [preview.keep.client, preview.remove.client];
    const fields: Record<ClientField, (keyof Client)[]> = {
      FullName: ['fullName'],
      Address: ['address'],
      City: ['city'],
      Phone: ['phone'],
      Mobile: ['mobile'],
      Email: ['email'],
      TaxCode: ['taxCode'],
      ShippingAddress: ['shippingAddress'],
      ShippingCity: ['shippingCity'],
      Source: ['sourceId', 'sourceDescription'],
      ReferredBy: ['referredByClientId'],
    };
    const taken = Object.fromEntries(
      (body.take ?? []).flatMap((field) => fields[field]).map((key) => [key, gone[key]]),
    );
    for (const row of [...this.quotes, ...this.repairs].filter((x) => x.clientId === gone.id))
      row.clientId = keepId;
    for (const client of this.clients.filter((c) => c.referredByClientId === gone.id))
      client.referredByClientId = keepId;
    this.formerCodes = [
      ...this.formerCodes.map((c) => (c.clientId === gone.id ? { ...c, clientId: keepId } : c)),
      { clientId: keepId, code: gone.code },
    ];
    this.remove(this.clients, gone.id, 'Client');
    this.log('Client', keepId, 'Merged', {
      Client: { old: `${gone.code} ${gone.fullName}`, new: `${kept.code} ${kept.fullName}` },
    });
    const merged = { ...kept, ...taken };
    if (merged.referredByClientId === keepId) merged.referredByClientId = null;
    return ok(this.saveClient(keepId, merged));
  }

  /** Who a client being entered may already be: the same tax code, number (its last nine digits) or e-mail. */
  private clientMatches(typed: ClientMatchRequest): ClientMatch[] {
    const digits = (v?: string | null) => (v ?? '').replace(/\D/g, '').slice(-9);
    const code = taxCodeKey;
    const same = (a: string, b: string, least: number) => a.length >= least && a === b;
    const phones = [digits(typed.phone), digits(typed.mobile)];
    return this.clients
      .filter((c) => c.id !== typed.exceptId)
      .map((c): ClientMatch => {
        const strong = same(code(typed.taxCode), code(c.taxCode), 5);
        const phone = phones.some(
          (p) => same(p, digits(c.phone), 6) || same(p, digits(c.mobile), 6),
        );
        const email = same(
          (typed.email ?? '').trim().toLowerCase(),
          (c.email ?? '').toLowerCase(),
          3,
        );
        const found = [strong && 'TaxCode', phone && 'Phone', email && 'Email'].filter(
          (f) => f !== false,
        );
        return {
          id: c.id,
          code: c.code,
          fullName: c.fullName,
          city: c.city,
          same: found as ClientMatch['same'],
          strong,
        };
      })
      .filter((m) => m.same.length > 0)
      .sort(
        (a, b) =>
          Number(b.strong) - Number(a.strong) || b.same.length - a.same.length || a.id - b.id,
      )
      .slice(0, 5);
  }

  private saveClient(id: number | null, body: Client): Client {
    const sources =
      this.get<{ id: number; description: string }[]>('/lookups/client-sources') ?? [];
    const before = id === null ? undefined : this.clients.find((c) => c.id === id);
    const client: Client = {
      ...before,
      ...body,
      id: id ?? this.id(),
      sourceDescription: sources.find((s) => s.id === body.sourceId)?.description ?? null,
      rowVersion: this.rowVersion(), // never refused: nobody else edits a visitor's own data
    };
    if (before) {
      Object.assign(before, client);
      for (const q of this.quotes.filter((x) => x.clientId === client.id))
        q.clientName = client.fullName;
      for (const r of this.repairs.filter((x) => x.clientId === client.id))
        r.clientName = client.fullName;
      this.log('Client', client.id, 'Updated', diff(before, client));
      return before;
    }
    this.clients.push(client);
    this.log('Client', client.id, 'Created');
    return client;
  }

  private saveQuote(id: number | null, body: UpsertQuoteRequest): QuoteDetail {
    const products = body.products ?? [];
    const serviceItems = this.get<ServiceItem[]>('/lookups/service-items') ?? [];
    const extraTypes = this.get<ExtraType[]>('/lookups/extra-types') ?? [];
    const schemes = this.get<IncentiveScheme[]>('/lookups/incentive-schemes') ?? [];
    const external = products.find((p) => p.role === 'ExternalUnit');
    const estimate = estimateQuotePrice(
      {
        predisposed: body.predisposed,
        vat: body.vat,
        manualDiscount: body.manualDiscount,
        externalUnit: { productId: external?.productId ?? null, quantity: external?.quantity ?? 1 },
        internalUnits: products
          .filter((p) => p.role === 'InternalUnit')
          .map((p) => ({ productId: p.productId, quantity: p.quantity })),
        ductedUnits: body.ductedUnits ?? [],
        serviceItems: body.serviceItems ?? [],
        extras: (body.extras ?? []).map((e) => ({
          extraTypeId: e.extraTypeId,
          selected: true,
          quantity: e.quantity,
        })),
        incentives: (body.incentives ?? []).map((i) => ({
          incentiveSchemeId: i.incentiveSchemeId,
          selected: true,
          mode: i.mode ?? null,
          value: i.value ?? null,
        })),
      },
      {
        products: this.products,
        serviceItems,
        extraTypes,
        vatOptions: this.get<VatOptionLookup[]>('/lookups/vat-options') ?? [],
        incentiveSchemes: schemes,
      },
    );
    // The API prices a saved quote with no rounding of its own (QuotePricingService).
    const finalPrice = round2(estimate.finalPrice);
    const before = id === null ? undefined : this.quotes.find((q) => q.id === id);
    const parent = this.quotes.find((q) => q.id === body.parentQuoteId);
    const number =
      before?.number ?? parent?.number ?? Math.max(0, ...this.quotes.map((q) => q.number)) + 1;
    const version =
      before?.version ??
      (parent
        ? Math.max(...this.quotes.filter((q) => q.number === number).map((q) => q.version)) + 1
        : 1);
    const client = this.clients.find((c) => c.id === body.clientId);
    const operator = (this.get<Operator[]>('/lookups/operators') ?? []).find(
      (o) => o.id === body.operatorId,
    );
    const now = this.now().toISOString();

    const quote: QuoteDetail = {
      ...(before ?? {
        id: this.id(),
        revision: 0,
        createdAt: now,
        currentStatus: 'Draft',
        surveyDone: false,
        recalled: false,
        confirmed: false,
        hasPdf: false,
        attachments: [],
        followUps: [],
        statusEvents: [{ id: this.id(), status: 'Draft', occurredAt: now, changedBy: DEMO_NAME }],
      }),
      rowVersion: this.rowVersion(),
      number,
      version,
      parentQuoteId: before ? before.parentQuoteId : body.parentQuoteId,
      clientId: body.clientId,
      clientName: client?.fullName ?? '',
      operatorId: body.operatorId,
      operatorName: operator?.name,
      department: body.department,
      predisposed: body.predisposed,
      vat: body.vat,
      manualDiscount: body.manualDiscount ?? 0,
      machinesPrice: round2(estimate.machinesPrice),
      installationPrice: round2(estimate.installationPrice),
      rounding: 0,
      finalPrice,
      installationAddress: body.installationAddress,
      installationCity: body.installationCity,
      installationPositionNotes: body.installationPositionNotes,
      floorPlanSketch: body.floorPlanSketch ?? null,
      products: products.map((line) => {
        const p = this.products.find((x) => x.id === line.productId);
        const list = p
          ? body.predisposed
            ? (p.pricePrepared ?? p.price)
            : (p.priceNotPrepared ?? p.price)
          : 0;
        return {
          id: this.id(),
          productId: line.productId,
          brand: p?.brand ?? '',
          model: p?.model ?? '',
          role: line.role,
          quantity: line.quantity,
          price: list,
          discountedPrice: list,
        };
      }),
      ductedUnits: (body.ductedUnits ?? []).map((d) => ({
        ...d,
        id: this.id(),
        outlets: d.outlets.map((o) => ({ ...o, id: this.id() })),
      })),
      serviceItems: (body.serviceItems ?? []).map((s) => {
        const item = serviceItems.find((x) => x.id === s.serviceItemId);
        return {
          id: this.id(),
          serviceItemId: s.serviceItemId,
          serviceItemName: item?.name ?? '',
          quantity: s.quantity,
          unitPrice: item?.price ?? 0,
        };
      }),
      extras: (body.extras ?? []).map((e) => {
        const type = extraTypes.find((x) => x.id === e.extraTypeId);
        return {
          id: this.id(),
          extraTypeId: e.extraTypeId,
          extraTypeCode: type?.code ?? '',
          extraTypeLabel: type?.label ?? '',
          quantityBased: type?.quantityBased ?? false,
          quantity: e.quantity,
          unitPrice: type?.defaultPrice ?? 0,
        };
      }),
      incentives: (body.incentives ?? []).map((i) => {
        const scheme = schemes.find((s) => s.id === i.incentiveSchemeId);
        const kept = before?.incentives.find((x) => x.incentiveSchemeId === i.incentiveSchemeId);
        return {
          incentiveSchemeId: i.incentiveSchemeId,
          code: scheme?.code ?? '',
          label: scheme?.label ?? '',
          kind: scheme?.kind ?? 'QuoteAmount',
          mode: i.mode ?? null,
          value: i.value ?? null,
          amount: estimate.incentiveAmounts?.[i.incentiveSchemeId] ?? null,
          customerAmount:
            estimate.invoiceDiscount?.schemeId === i.incentiveSchemeId
              ? estimate.invoiceDiscount.customerAmount
              : null,
          requiresConfirmation: scheme?.requiresConfirmation ?? false,
          confirmed: kept?.confirmed ?? false,
        };
      }),
    } as QuoteDetail;

    if (before) {
      Object.assign(before, quote);
      this.log('Quote', quote.id, 'Updated', { finalPrice: { old: undefined, new: finalPrice } });
      return before;
    }
    this.quotes.push(quote);
    this.log('Quote', quote.id, 'Created');
    return quote;
  }

  private sameStore(a: QuoteDetail, b: QuoteDetail): boolean {
    return (a as { storeId?: number }).storeId === (b as { storeId?: number }).storeId;
  }

  /** Mirrors `QuoteService`'s copies: the content at today's prices, numbered by kind, as a new draft. */
  private copyQuote(
    id: number,
    kind: 'revision' | 'version' | 'duplicate',
    clientId?: number,
  ): DemoResponse {
    return this.withRow(this.quotes, id, (source) => {
      const forClient = clientId ?? source.clientId;
      const sameClient = forClient === source.clientId;
      const series = this.quotes.filter(
        (q) => q.number === source.number && this.sameStore(q, source),
      );
      const copy = this.saveQuote(null, {
        clientId: forClient,
        operatorId: source.operatorId,
        department: source.department,
        predisposed: source.predisposed,
        vat: source.vat,
        manualDiscount: source.manualDiscount,
        ...(sameClient
          ? {
              installationAddress: source.installationAddress,
              installationCity: source.installationCity,
              installationPositionNotes: source.installationPositionNotes,
              floorPlanSketch: source.floorPlanSketch,
            }
          : {}),
        products: source.products.map(({ productId, role, quantity }) => ({
          productId,
          role,
          quantity,
        })),
        ductedUnits: source.ductedUnits,
        serviceItems: source.serviceItems.map(({ serviceItemId, quantity }) => ({
          serviceItemId,
          quantity,
        })),
        extras: source.extras.map(({ extraTypeId, quantity }) => ({ extraTypeId, quantity })),
        incentives: source.incentives.map((i) => ({
          incentiveSchemeId: i.incentiveSchemeId,
          mode: i.mode,
          value: i.value,
        })),
      });
      if (kind !== 'duplicate') {
        const revisions = series.filter((q) => q.version === source.version).map((q) => q.revision);
        Object.assign(copy, {
          number: source.number,
          version:
            kind === 'revision' ? source.version : Math.max(...series.map((q) => q.version)) + 1,
          revision: kind === 'revision' ? Math.max(...revisions) + 1 : 0,
          parentQuoteId: source.parentQuoteId ?? source.id,
        });
      }
      Object.assign(copy, { storeId: (source as { storeId?: number }).storeId });
      return ok(copy);
    });
  }

  /** A few of the oldest open quotes to chase, around today: the recorded data has none. */
  private addFollowUps(): void {
    for (const quote of this.quotes) quote.followUps ??= [];
    const open = this.quotes
      .filter((q) => !q.confirmed)
      .sort((a, b) => a.createdAt.localeCompare(b.createdAt));
    [
      { days: -2, note: 'Asked to think about the indoor unit: call again' },
      { days: 0, note: 'Send the brochure of the quieter model' },
      { days: 0, note: 'Wants to know when the work could start' },
      { days: 4, note: 'Back from holiday' },
    ].forEach(({ days, note }, i) => {
      if (open[i])
        this.putFollowUp(open[i], { dueDate: addDays(toLocalDateIso(this.now()), days), note });
    });
  }

  private putFollowUp(
    quote: QuoteDetail,
    body: SaveFollowUpRequest,
    before?: QuoteFollowUp,
  ): QuoteFollowUp {
    const ownerId = body.ownerId ?? before?.ownerId ?? DEMO_USER_ID;
    const saved: QuoteFollowUp = {
      id: before?.id ?? this.id(),
      createdAt: before?.createdAt ?? this.now().toISOString(),
      createdBy: DEMO_NAME,
      dueDate: `${day(body.dueDate)}T00:00:00Z`,
      note: body.note ?? null,
      ownerId,
      ownerName: this.members?.find((x) => x.userId === ownerId)?.displayName ?? DEMO_NAME,
      doneAt: null,
      doneBy: null,
    };
    quote.followUps = [...quote.followUps.filter((f) => f !== before), saved].sort(byFollowUp);
    return saved;
  }

  private withFollowUp(
    m: RegExpMatchArray,
    change: (q: QuoteDetail, f: QuoteFollowUp) => DemoResponse,
  ): DemoResponse {
    return this.withRow(this.quotes, +m[1], (q) => {
      const followUp = q.followUps.find((f) => f.id === +m[2]);
      return followUp ? change(q, followUp) : notFound();
    });
  }

  private moveQuote(id: number, status: QuoteStatus, notes?: string): DemoResponse {
    return this.withRow(this.quotes, id, (q) => {
      const refused = status === 'Confirmed' && this.unitsRefused(q.products);
      if (refused) return refused;
      const now = this.now().toISOString();
      if (status === 'SurveyDone') Object.assign(q, { surveyDone: true, surveyDate: now });
      if (status === 'Recalled')
        Object.assign(q, { recalled: true, recalledDate: now, recallNotes: notes });
      if (status === 'Confirmed') Object.assign(q, { confirmed: true, confirmedDate: now });
      q.currentStatus = status;
      q.statusEvents.push({
        id: this.id(),
        status,
        occurredAt: now,
        notes: notes ?? null,
        changedBy: DEMO_NAME,
      });
      this.log('Quote', q.id, 'Updated', { currentStatus: { new: status } });
      return noContent();
    });
  }

  private saveRepair(id: number | null, body: UpsertRepairRequest): RepairDetail {
    const serviceItems = this.get<ServiceItem[]>('/lookups/service-items') ?? [];
    const lines = (body.serviceItems ?? []).map((s) => {
      const item = serviceItems.find((x) => x.id === s.serviceItemId);
      return {
        id: this.id(),
        serviceItemId: s.serviceItemId,
        serviceItemName: item?.name ?? '',
        quantity: s.quantity,
        unitPrice: item?.price ?? 0,
      };
    });
    const before = id === null ? undefined : this.repairs.find((r) => r.id === id);
    const repair: RepairDetail = {
      ...(before ?? {
        id: this.id(),
        status: body.urgent ? 'Urgent' : 'New',
        insertedAt: this.now().toISOString(),
        hasPdf: false,
        scheduleEntries: [],
      }),
      ...body,
      rowVersion: this.rowVersion(),
      clientName: this.clients.find((c) => c.id === body.clientId)?.fullName ?? '',
      serviceItems: lines,
      total: round2(
        lines.reduce((sum, l) => sum + l.unitPrice * l.quantity, 0) + (body.rounding ?? 0),
      ),
    } as RepairDetail;
    if (before) {
      Object.assign(before, repair);
      this.log('Repair', repair.id, 'Updated');
      return before;
    }
    this.repairs.push(repair);
    this.log('Repair', repair.id, 'Created');
    return repair;
  }

  private setRepairStatus(repair: RepairDetail, status: RepairDetail['status']): void {
    repair.status = status;
    this.repairEvents.push({
      kind: 'Repair',
      entityId: repair.id,
      reference: `#${repair.id}`,
      clientName: repair.clientName,
      status,
      occurredAt: this.now().toISOString(),
      changedBy: DEMO_NAME,
    });
    this.log('Repair', repair.id, 'Updated', { status: { new: status } });
  }

  private saveInstallation(
    id: number | null,
    body: UpsertScheduledInstallationRequest,
  ): DemoResponse {
    const quote = this.quotes.find((q) => q.id === body.quoteId);
    if (!quote) return problem(400, 'Choose a quote for the installation.');
    if (
      id === null &&
      !body.another &&
      this.installations.some((i) => i.quoteId === quote.id && i.status !== 'NotDone')
    ) {
      return problem(
        400,
        'This quote already has a scheduled installation — change that one, or plan another one for the same quote.',
      );
    }
    const client = this.clients.find((c) => c.id === quote.clientId);
    const before = id === null ? undefined : this.installations.find((i) => i.id === id);
    const halfDays = body.halfDays ?? null;
    const time = { date: body.date, slot: startingSlot(body.slot, halfDays), halfDays };
    if (
      isOver(before) &&
      (!sameTime(before!, time) || !samePeople(before!.installers, body.installerIds ?? []))
    )
      return problem(400, OVER);
    const clash = this.installationClash({ ...body, ...time }, before);
    if (clash) return clash;
    const installation: ScheduledInstallation = {
      ...(before ?? {
        id: this.id(),
        storeId: this.me().storeId ?? 1,
        hasReportPdf: false,
        ...PLANNED,
      }),
      ...(before && startsAnew(before, time)),
      quoteId: quote.id,
      quoteNumber: displayNumber(quote),
      clientName: quote.clientName,
      city: quote.installationCity ?? client?.city ?? null,
      ...time,
      notes: body.notes,
      installers: this.installerSummaries(body.installerIds ?? []),
      floorPlanSketch: body.floorPlanSketch ?? null,
      rowVersion: this.rowVersion(),
      updatedAt: this.now().toISOString(),
      updatedBy: DEMO_NAME,
    } as ScheduledInstallation;
    if (before) {
      Object.assign(before, installation);
      this.log('ScheduledInstallation', installation.id, 'Updated');
      return ok(before);
    }
    this.installations.push(installation);
    this.log('ScheduledInstallation', installation.id, 'Created');
    return ok(installation);
  }

  /** Installations, repair visits and reserved time in the calendar's one shape. */
  private appointments(): Appointment[] {
    return [
      ...this.installations.map((i): Appointment => ({
        id: i.id,
        type: 'Installation',
        storeId: i.storeId,
        jobId: i.quoteId,
        reference: i.quoteNumber,
        clientName: i.clientName,
        city: i.city,
        date: i.date,
        slot: i.slot,
        halfDays: i.halfDays,
        notes: i.notes,
        rowVersion: i.rowVersion,
        installers: i.installers,
        status: i.status,
        statusReason: i.statusReason,
        statusAt: i.statusAt,
      })),
      ...this.repairs.flatMap((r) =>
        r.scheduleEntries.map((v): Appointment => ({
          id: v.id,
          type: 'Repair',
          storeId: r.storeId,
          jobId: r.id,
          reference: `#${r.id}`,
          clientName: r.clientName,
          city: this.clients.find((c) => c.id === r.clientId)?.city ?? null,
          date: v.date,
          slot: v.slot,
          halfDays: null,
          notes: v.notes,
          rowVersion: v.rowVersion,
          status: v.status,
          statusReason: v.statusReason,
          statusAt: v.statusAt,
          installers:
            v.installerId === null ? [] : [{ id: v.installerId, name: v.installerName ?? '' }],
        })),
      ),
      ...this.blocks,
    ];
  }

  /** How long a quote takes to install, as `InstallationEstimates` in the API. */
  private estimateInstallation(quote: QuoteDetail): InstallationEstimate {
    const times = this.get<InstallationTimes>('/admin/installation-times');
    if (!times || (!times.outdoorUnitHours && !times.indoorUnitHours))
      return { hours: null, halfDays: null };
    const extras = this.get<ExtraType[]>('/lookups/extra-types') ?? [];
    const sum = <T>(rows: T[], of: (row: T) => number) =>
      rows.reduce((total, row) => total + of(row), 0);
    const indoor = quote.predisposed
      ? (times.preparedIndoorUnitHours ?? times.indoorUnitHours)
      : times.indoorUnitHours;
    const hours =
      sum(
        quote.products,
        (p) => p.quantity * (p.role === 'ExternalUnit' ? times.outdoorUnitHours : indoor),
      ) +
      sum(
        quote.ductedUnits.flatMap((d) => d.outlets),
        (o) => o.ventCount * times.airOutletHours,
      ) +
      sum(
        quote.extras,
        (e) => e.quantity * (extras.find((x) => x.id === e.extraTypeId)?.installationHours ?? 0),
      );
    if (hours <= 0) return { hours: null, halfDays: null };
    return {
      hours,
      halfDays: Math.min(Math.max(Math.ceil((hours * 2) / times.hoursPerDay), 1), MAX_HALF_DAYS),
    };
  }

  /** Confirmed quotes without an installation and open repairs without a visit, as `UnscheduledJobs` in the API. */
  private unscheduledJobs(): UnscheduledJob[] {
    const installed = new Set(
      this.installations.filter((i) => i.status !== 'NotDone').map((i) => i.quoteId),
    );
    const over = this.closedRepairStatuses();
    const cityOf = (clientId: number) => this.clients.find((c) => c.id === clientId)?.city ?? null;
    return [
      ...this.quotes
        .filter((q) => q.currentStatus === 'Confirmed' && !installed.has(q.id))
        .map((q): UnscheduledJob => ({
          type: 'Installation',
          jobId: q.id,
          storeId: q.storeId,
          reference: displayNumber(q),
          clientName: q.clientName,
          city: q.installationCity ?? cityOf(q.clientId),
          urgent: false,
          description: null,
          estimatedHalfDays: this.estimateInstallation(q).halfDays,
          since:
            q.statusEvents
              .filter((e) => e.status === 'Confirmed')
              .map((e) => e.occurredAt)
              .sort()
              .at(-1) ?? q.createdAt,
        })),
      ...this.repairs
        .filter(
          (r) =>
            !over.includes(r.status) &&
            r.status !== 'AwaitingPayment' &&
            r.scheduleEntries.every((v) => v.status === 'NotDone'),
        )
        .map((r): UnscheduledJob => ({
          type: 'Repair',
          jobId: r.id,
          storeId: r.storeId,
          reference: `#${r.id}`,
          clientName: r.clientName,
          city: cityOf(r.clientId),
          urgent: r.urgent,
          description: r.description,
          since: r.insertedAt,
          estimatedHalfDays: null,
        })),
    ];
  }

  private scheduleJob(body: ScheduleJobRequest): DemoResponse {
    const { slot } = body;
    const planned = (id: number) => ok(this.appointments().find((a) => a.id === id));
    if (body.type === 'Repair') {
      if (body.installerIds.length > 1)
        return problem(400, 'One installer goes on a repair visit.');
      return this.withRow(this.repairs, body.jobId, (repair) => {
        const visit = { ...body, installerId: body.installerIds[0] ?? null };
        const clash = this.visitClash(visit);
        if (clash) return clash;
        const entry = { id: this.id(), ...this.visitOf(visit) };
        repair.scheduleEntries.push(entry);
        return planned(entry.id);
      });
    }
    if (slot === null) return problem(400, 'Choose the time of day of the installation.');
    const saved = this.saveInstallation(null, {
      ...body,
      quoteId: body.jobId,
      slot,
      notes: body.notes ?? undefined,
    });
    return saved.status === 200 ? planned((saved.body as ScheduledInstallation).id) : saved;
  }

  /** How much needs someone to step in on `today`, by kind; the rules are `Attention` in the API. */
  private attention(today: string): Attention[] {
    const exports = this.get<ErpExportList>('/erp-exports');
    const limits = this.attentionLimits();
    const count = (
      rows: QuoteDetail[] | RepairDetail[] | ScheduledInstallation[],
      kind: AttentionKind,
      limit: number | null = null,
    ): Attention => ({
      kind,
      limit,
      count: this.needingAttention(
        new URLSearchParams({ attention: kind, today }),
        rows as { id: number }[],
      ).length,
    });
    return [
      count(this.quotes, 'IdleQuotes', limits.idleQuoteDays),
      count(this.quotes, 'OverdueFollowUps'),
      count(this.installations, 'LateInstallations'),
      count(this.repairs, 'LateVisits'),
      { kind: 'FailedExports', count: exports?.failed ?? 0, limit: null },
      { kind: 'StalledExports', count: exports?.stalled ?? 0, limit: limits.stalledExportHours },
    ];
  }

  private attentionLimits(): AttentionLimits {
    return this.get<AttentionLimits>('/admin/attention-limits')!;
  }

  /** The rows of the kind a list request asks for with `attention`; all of them without it. */
  private needingAttention<T extends { id: number }>(params: URLSearchParams, rows: T[]): T[] {
    const kind = params.get('attention');
    if (!kind) return rows;
    const today = day(params.get('today')) || day(new Date().toISOString());
    const limits = this.attentionLimits();
    const late = (a: PlannedTime & { status: string }) =>
      daysOf(a).at(-1)!.day < today &&
      day(a.date) >= addDays(today, -limits.appointmentDays) &&
      a.status !== 'Done' &&
      a.status !== 'NotDone';
    const quiet = addDays(today, -limits.idleQuoteDays);
    const tests: Record<string, (row: never) => boolean> = {
      IdleQuotes: (q: QuoteDetail) =>
        this.stillOpen(q) &&
        day(q.createdAt) >= addDays(today, -limits.quoteDays) &&
        day(q.createdAt) < quiet &&
        q.statusEvents.every((e) => day(e.occurredAt) < quiet) &&
        q.followUps.every((f) => f.doneAt && day(f.doneAt) < quiet),
      OverdueFollowUps: (q: QuoteDetail) =>
        q.followUps.some((f) => !f.doneAt && day(f.dueDate) < today),
      LateInstallations: (i: ScheduledInstallation) => late(i),
      LateVisits: (r: RepairDetail) =>
        !this.closedRepairStatuses().includes(r.status) && r.scheduleEntries.some(late),
    };
    return rows.filter((row) => tests[kind]?.(row as never));
  }

  private closedRepairStatuses(): string[] {
    return (
      this.get<RepairStatusLookup[]>('/lookups/repair-statuses')
        ?.filter((s) => s.isTerminal)
        .map((s) => s.code) ?? []
    );
  }

  private moveAppointment(id: number, body: RescheduleAppointmentRequest): DemoResponse {
    const moved = () => ok(this.appointments().find((a) => a.id === id));
    const visit = this.repairs.flatMap((r) => r.scheduleEntries).find((v) => v.id === id);
    if (visit) {
      if (body.installerIds.length > 1)
        return problem(400, 'One installer goes on a repair visit.');
      const plan = { ...body, installerId: body.installerIds[0] ?? null, notes: visit.notes };
      const changed = plan.installerId !== visit.installerId || !sameTime(visit, visitTime(plan));
      if (changed && isOver(visit)) return problem(400, OVER);
      const clash = changed ? this.visitClash(plan, visit) : null;
      if (clash) return clash;
      Object.assign(visit, this.visitOf(plan, visit));
      return moved();
    }
    const block = this.blocks.find((b) => b.id === id);
    if (block) {
      if (body.slot === null) return problem(400, 'Choose the time of day it starts.');
      return this.saveBlock(block, {
        ...body,
        slot: body.slot,
        halfDays: block.halfDays,
        notes: block.notes ?? '',
      });
    }
    return this.withRow(this.installations, id, (i) => {
      if (body.slot === null) return problem(400, 'Choose the time of day of the installation.');
      const slot = startingSlot(body.slot, i.halfDays);
      if (body.rowVersion && body.rowVersion !== i.rowVersion) {
        return problem(409, 'Someone else changed this appointment meanwhile.');
      }
      if (isOver(i)) return problem(400, OVER);
      const clash = this.installationClash({ ...body, slot, halfDays: i.halfDays }, i);
      if (clash) return clash;
      Object.assign(i, startsAnew(i, { date: body.date, slot }), {
        date: body.date,
        slot,
        installers: this.installerSummaries(body.installerIds),
        rowVersion: this.rowVersion(),
        updatedAt: this.now().toISOString(),
        updatedBy: DEMO_NAME,
      });
      this.log('ScheduledInstallation', i.id, 'Updated', {
        date: { new: body.date },
        slot: { new: slot },
      });
      return moved();
    });
  }

  /** How far a job has come, as `AppointmentService.SetStatusAsync` in the API. */
  private setStatus(
    id: number,
    { status, reason, rowVersion, acceptConflicts }: SetAppointmentStatusRequest,
  ): DemoResponse {
    const job = [...this.installations, ...this.repairs.flatMap((r) => r.scheduleEntries)].find(
      (x) => x.id === id,
    );
    const before = this.appointments().find((a) => a.id === id);
    if (!job || !before)
      return before ? problem(400, 'Reserved time has no status.') : problem(404, 'Not found.');
    if (rowVersion && rowVersion !== job.rowVersion)
      return problem(409, 'Someone else changed this appointment meanwhile.');
    if (status === 'NotDone' && !reason?.trim()) return problem(400, 'Say why it was not done.');
    if (before.status === 'NotDone' && status !== 'NotDone' && !acceptConflicts) {
      const clash = this.clash(
        before.installers.map((x) => x.id),
        before,
        { visit: before.type === 'Repair', moved: false, exceptId: id },
      );
      if (clash) return clash;
    }
    Object.assign(job, {
      status,
      statusReason: status === 'NotDone' ? reason!.trim() : null,
      statusAt: status === 'Planned' ? null : this.now().toISOString(),
      rowVersion: this.rowVersion(),
    });
    return ok(this.appointments().find((a) => a.id === id));
  }

  /** Today's calendar for the dashboard: what is still to do first, by the time of day it takes today. */
  private todayBoard(slotOrder: Map<string, number>): Dashboard['today'] {
    const today = toLocalDateIso(this.now());
    const all = this.appointments().flatMap((a) => {
      const now = daysOf(a).find((d) => d.day === today);
      return now
        ? [{ a, order: (isOver(a) ? 100 : 0) + (now.slot ? (slotOrder.get(now.slot) ?? 0) : 50) }]
        : [];
    });
    const jobs = all.map(({ a }) => a).filter((a) => a.type !== 'Block');
    return {
      total: jobs.length,
      done: jobs.filter((a) => a.status === 'Done').length,
      notDone: jobs.filter((a) => a.status === 'NotDone').length,
      items: all
        .sort((x, y) => x.order - y.order || x.a.id - y.a.id)
        .slice(0, 12)
        .map(({ a }) => a),
    };
  }

  /** Reserves time, or changes what `block` reserves. */
  private saveBlock(block: Appointment | null, body: SaveTimeBlockRequest): DemoResponse {
    if (!body.notes?.trim()) return problem(400, 'Say what the time is reserved for.');
    if (!body.installerIds?.length) return problem(400, 'Choose whose time to reserve.');
    if (block && body.rowVersion && body.rowVersion !== block.rowVersion) {
      return problem(409, 'Someone else changed this appointment meanwhile.');
    }
    const when = {
      date: body.date,
      slot: startingSlot(body.slot, body.halfDays),
      halfDays: body.halfDays ?? null,
    };
    const clash = this.installationClash({ ...body, ...when }, block ?? undefined);
    if (clash) return clash;
    const plan = {
      ...when,
      notes: body.notes.trim(),
      installers: this.installerSummaries(body.installerIds),
      rowVersion: this.rowVersion(),
    };
    if (block) return ok(Object.assign(block, plan));
    const { storeId } = this.storeOf(undefined);
    const reserved: Appointment = {
      id: this.id(),
      type: 'Block',
      storeId,
      jobId: null,
      reference: null,
      clientName: null,
      city: null,
      ...PLANNED,
      ...plan,
    };
    this.blocks.push(reserved);
    return ok(reserved);
  }

  private visitOf(
    body: SaveRepairScheduleEntryRequest,
    before?: RepairScheduleEntry,
  ): Omit<RepairScheduleEntry, 'id'> {
    return {
      ...(before
        ? {
            status: before.status,
            statusReason: before.statusReason,
            statusAt: before.statusAt,
            ...startsAnew(before, visitTime(body)),
          }
        : PLANNED),
      rowVersion: this.rowVersion(),
      installerId: body.installerId ?? null,
      installerName: this.installerName(body.installerId),
      date: body.date,
      slot: body.slot ?? null,
      notes: body.notes ?? null,
    };
  }

  /** The 409 for a visit whose installer is out at that time; null when free or accepted. */
  private visitClash(
    body: SaveRepairScheduleEntryRequest,
    before?: RepairScheduleEntry,
  ): DemoResponse | null {
    if (body.acceptConflicts) return null;
    const moved = !before || !sameTime(before, visitTime(body));
    return this.clash(body.installerId ? [body.installerId] : [], visitTime(body), {
      visit: true,
      moved,
      exceptId: before?.id,
    });
  }

  /** The 409 for an installation, or reserved time, whose crew is booked; an edit that moves nothing asks only about whom it adds. */
  private installationClash(
    body: Pick<RescheduleAppointmentRequest, 'installerIds' | 'acceptConflicts'> & PlannedTime,
    before?: Pick<Appointment, 'id' | 'installers'> & PlannedTime,
  ): DemoResponse | null {
    if (body.acceptConflicts) return null;
    const moved = !before || !sameTime(before, body);
    const asked = moved
      ? body.installerIds
      : body.installerIds.filter((id) => !before.installers.some((x) => x.id === id));
    return this.clash(asked, body, { visit: false, moved, exceptId: before?.id });
  }

  /**
   * As `ScheduleConflicts` in the API: on some day the time bands overlap; two visits in one half-day do not clash. A
   * closed day is in the way of what is `moved` to it, and leave of whoever takes it. Without `off`, only bookings are.
   */
  private clash(
    installerIds: number[],
    when: PlannedTime,
    {
      visit,
      moved,
      exceptId,
      off = true,
    }: { visit: boolean; moved: boolean; exceptId?: number; off?: boolean },
  ): DemoResponse | null {
    const planned = daysOf(when);
    const days = new Map(planned.map((d) => [d.day, d]));
    const over = this.closedRepairStatuses();
    const closed = new Set(this.repairs.filter((r) => over.includes(r.status)).map((r) => r.id));
    const conflicts: ScheduleConflict[] = this.appointments()
      .filter(
        (a) =>
          a.id !== exceptId &&
          a.status !== 'NotDone' &&
          !(a.type === 'Repair' && closed.has(a.jobId!)),
      )
      .filter((a) =>
        daysOf(a).some((d) => overlap(d, days.get(d.day), visit && a.type === 'Repair')),
      )
      .flatMap((a) =>
        a.installers
          .filter((x) => installerIds.includes(x.id))
          .map((x) => ({
            installerId: x.id,
            installerName: x.name,
            kind: a.type,
            date: a.date,
            slot: a.slot,
            halfDays: a.halfDays,
            reference: a.type === 'Block' ? a.notes : a.reference,
            clientName: a.clientName,
            otherStoreName: null,
          })),
      );
    if (off) {
      conflicts.unshift(
        ...this.offBetween(planned[0].day, planned.at(-1)!.day)
          .filter((d) => (d.installerId === null ? moved : installerIds.includes(d.installerId)))
          .filter((d) => daysOf(timeOff(d)).some((x) => overlap(x, days.get(x.day), false)))
          .map((d): ScheduleConflict => ({
            installerId: d.installerId,
            installerName: d.installerName,
            kind: d.installerId === null ? 'Holiday' : 'Leave',
            date: d.firstDay,
            slot: d.slot ?? 'FullDay',
            halfDays: timeOff(d).halfDays ?? null,
            reference: d.name,
            clientName: null,
            otherStoreName: null,
          })),
      );
    }
    if (conflicts.length === 0) return null;
    const { status, body } = problem(409, 'Not free at that time.');
    return { status, body: { ...(body as object), conflicts } };
  }

  /** What is off from one day to another, a holiday of every year on its date in each: `DaysOff` in the API. */
  private offBetween(from: string, to: string): DayOff[] {
    const years = Array.from(
      { length: +to.slice(0, 4) - +from.slice(0, 4) + 2 },
      (_, i) => +from.slice(0, 4) - 1 + i,
    );
    return this.daysOff
      .flatMap((d) =>
        d.everyYear
          ? years
              .filter((year) => year >= +d.firstDay.slice(0, 4))
              .map((year): DayOff => ({
                ...d,
                firstDay: year + d.firstDay.slice(4),
                lastDay:
                  year + +d.lastDay.slice(0, 4) - +d.firstDay.slice(0, 4) + d.lastDay.slice(4),
              }))
          : [d],
      )
      .filter((d) => day(d.firstDay) <= to && day(d.lastDay) >= from);
  }

  private saveDayOff(entry: DayOff | null, body: SaveDayOffRequest): DemoResponse {
    const leave = body.installerId != null;
    if (!leave && !body.name?.trim())
      return problem(400, 'Name the holiday, or say why the company is closed.');
    const saved: DayOff = {
      id: entry?.id ?? this.id(),
      installerId: body.installerId ?? null,
      installerName: this.installerName(body.installerId),
      name: leave ? null : body.name!.trim(),
      firstDay: body.firstDay,
      lastDay: body.lastDay ?? body.firstDay,
      slot: body.slot ?? null,
      everyYear: body.everyYear ?? false,
    };
    if (day(saved.lastDay) < day(saved.firstDay))
      return problem(400, 'The last day off is before the first.');
    if (leave && !body.acceptConflicts) {
      const clash = this.clash([body.installerId!], timeOff(saved), {
        visit: false,
        moved: false,
        off: false,
      });
      if (clash) return clash;
    }
    if (entry) Object.assign(entry, saved);
    else this.daysOff.push(saved);
    this.log('DayOff', saved.id, entry ? 'Updated' : 'Created', {
      firstDay: { new: saved.firstDay },
      lastDay: { new: saved.lastDay },
    });
    return ok(saved);
  }

  private addTemplate(body: Partial<PdfTemplate>): PdfTemplate {
    const template = {
      ...body,
      id: this.id(),
      isActive: false,
      isSystemDefault: false,
      updatedAt: this.now().toISOString(),
      updatedBy: DEMO_NAME,
    } as PdfTemplate;
    this.templates.push(template);
    this.log('PdfTemplate', template.id, 'Created');
    return template;
  }

  // ---- Helpers -----------------------------------------------------------------------------------

  private get<T>(path: string): T | undefined {
    return this.responses.get(path) as T | undefined;
  }

  private found(row: unknown): DemoResponse {
    return row === undefined ? notFound() : ok(row);
  }

  private withRow<T extends { id: number }>(
    rows: T[],
    id: number,
    then: (row: T) => DemoResponse,
  ): DemoResponse {
    const row = rows.find((r) => r.id === id);
    return row ? then(row) : notFound();
  }

  private remove<T extends { id: number }>(rows: T[], id: number, entity: string): DemoResponse {
    const index = rows.findIndex((r) => r.id === id);
    if (index < 0) return notFound();
    rows.splice(index, 1);
    this.log(entity, id, 'Deleted');
    return noContent();
  }

  private installerSummaries(ids: number[]) {
    const installers = this.get<{ id: number; name: string }[]>('/lookups/installers') ?? [];
    return ids.map((id) => ({ id, name: installers.find((i) => i.id === id)?.name ?? `#${id}` }));
  }

  private installerName(id: number | null | undefined): string | null {
    return id == null ? null : this.installerSummaries([id])[0].name;
  }

  private log(
    entity: string,
    key: number,
    action: AuditAction,
    changes: Record<string, AuditChange> = {},
  ): void {
    this.audit.push({
      id: this.id(),
      at: this.now().toISOString(),
      userName: DEMO_USER,
      entity,
      entityKey: String(key),
      action,
      changes,
    });
  }

  private id(): number {
    return this.nextId++;
  }

  private rowVersion(): string {
    return `demo-${this.id()}`;
  }
}

const REFERENCE_DEFAULT_SORT: Record<string, string> = {
  installers: 'name',
  operators: 'name',
  'client-sources': 'description',
  products: 'brand',
  'product-types': 'name',
  'service-items': 'name',
  'extra-types': 'sortOrder',
  'incentive-schemes': 'sortOrder',
  'price-lists': 'description',
};

const REFERENCE_ENTITY: Record<string, string> = {
  installers: 'Installer',
  operators: 'Operator',
  'client-sources': 'ClientSource',
  products: 'Product',
  'product-types': 'ProductType',
  'service-items': 'ServiceItem',
  'extra-types': 'ExtraType',
  'incentive-schemes': 'IncentiveScheme',
  'price-lists': 'ProductPriceList',
};

function memberUserId(id: number): string {
  return `00000000-0000-4000-8000-${String(id).padStart(12, '0')}`;
}

function member(
  id: number,
  email: string,
  displayName: string,
  role: Member['role'],
  isYou: boolean,
): Member {
  return {
    id,
    userId: memberUserId(id),
    email,
    displayName,
    role,
    allStores: true,
    storeIds: [],
    installerId: null,
    isActive: true,
    isYou,
  };
}

/** Still to do by `today`, by anyone or by the demo's own user. */
function isDue(f: QuoteFollowUp, today: string, mine: boolean): boolean {
  return !f.doneAt && day(f.dueDate) <= today && (!mine || f.ownerId === DEMO_USER_ID);
}

/** Still to do first, by day; then done, the latest first. */
function byFollowUp(a: QuoteFollowUp, b: QuoteFollowUp): number {
  return a.doneAt || b.doneAt
    ? Number(!!a.doneAt) - Number(!!b.doneAt) || (b.doneAt ?? '').localeCompare(a.doneAt ?? '')
    : a.dueDate.localeCompare(b.dueDate) || a.id - b.id;
}

function pricesIn(product: Row, changedBy: string, validFrom: string): ProductPrice {
  const p = product as unknown as ProductPrice;
  return {
    validFrom,
    price: p.price,
    pricePrepared: p.pricePrepared ?? null,
    priceNotPrepared: p.priceNotPrepared ?? null,
    hydronicPrice: p.hydronicPrice ?? null,
    extraPrice: p.extraPrice ?? 0,
    changedBy,
  };
}

function displayNumber(q: { number: number; version: number; revision: number }): string {
  return q.revision > 0 ? `${q.number}/${q.version}.${q.revision}` : `${q.number}/${q.version}`;
}

function round2(n: number): number {
  return Math.round(n * 100) / 100;
}

function mondayOf(date: Date): string {
  const d = new Date(Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()));
  d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7));
  return d.toISOString().slice(0, 10);
}

function addDays(isoDay: string, days: number): string {
  const d = new Date(`${isoDay}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

/** The top-level fields that changed, for the audit log. */
function diff(before: object, after: object): Record<string, AuditChange> {
  const changes: Record<string, AuditChange> = {};
  for (const [key, value] of Object.entries(after)) {
    const old = (before as Record<string, unknown>)[key];
    if (typeof value !== 'object' && old !== value) changes[key] = { old, new: value };
  }
  return changes;
}
