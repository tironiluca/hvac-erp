import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Observable, catchError, filter, merge, of, switchMap } from 'rxjs';
import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { CalendarRealtimeService } from '../../../core/services/calendar-realtime.service';
import { CalendarPrefsService } from '../../../core/services/calendar-prefs.service';
import { DaysOffService } from '../../../core/services/days-off.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { ScheduleConflictsService } from '../../../shared/schedule-conflicts/schedule-conflicts.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { DayOff } from '../../../core/models/day-off.model';
import { Installer } from '../../../core/models/lookup.model';
import {
  Appointment,
  AppointmentType,
  RescheduleAppointmentRequest,
  UnscheduledJob,
} from '../../../core/models/appointment.model';
import { DaySlot, InstallerSummary } from '../../../core/models/installation.model';
import { toLocalDateTimeIso } from '../../../core/utils/date.util';
import { isOver } from '../../../shared/appointment-status/appointment-status';
import { AppointmentStatusComponent } from '../../../shared/appointment-status/appointment-status.component';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { offByDay } from '../../../shared/days-off/days-off';
import {
  daysOf,
  lasting,
  lengthInWords,
  startingSlot,
} from '../../../shared/planned-time/planned-time';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';
import { CalendarViewersComponent } from './calendar-viewers.component';
import { CrewLane, crewLanes, laneOfCrew, membersOfCrew } from './crew-lanes';
import { DayOffNoteComponent } from './day-off-note.component';
import {
  JobPlan,
  ScheduleJobData,
  ScheduleJobDialogComponent,
} from './schedule-job-dialog.component';
import {
  TimeBlockData,
  TimeBlockDialogComponent,
  TimeBlockOutcome,
} from './time-block-dialog.component';
import { UnscheduledJobsComponent } from './unscheduled-jobs.component';
import { UnscheduledJobsStore } from './unscheduled-jobs.store';
import { VisitInstallerDialogComponent } from './visit-installer-dialog.component';

type ViewMode = 'week' | 'month';
/** A crew lane's id, or the bucket for appointments whose installers have no crew working there. */
type LaneId = string;
const NO_CREW: LaneId = 'none';

const HALF_DAY_SLOTS: DaySlot[] = ['Morning', 'Afternoon'];
const SLOT_SORT: Record<DaySlot, number> = { FullDay: 0, Morning: 1, Afternoon: 2 };
/** By time of day; what has only a day, a repair visit, comes last. */
const byTime = (a: Piece, b: Piece) => timeOf(a) - timeOf(b);
const timeOf = (a: Piece) => (a.slot === null ? 3 : SLOT_SORT[a.slot]);

/** Deterministic per-crew accent — index by (crew - 1); the "no crew" lane uses a neutral token. */
const CREW_COLORS = [
  '#1e88e5',
  '#8e24aa',
  '#00897b',
  '#f4511e',
  '#3949ab',
  '#c0ca33',
  '#d81b60',
  '#00acc1',
];

/** An appointment on one of the days it takes. */
interface Piece {
  item: Appointment;
  /** The time band it takes of this day; null for a repair visit some time that day. */
  slot: DaySlot | null;
  /** Which of its days this is, from 1. It is moved by the first. */
  day: number;
  days: number;
}

/** One droppable band inside a (crew, day) cell of the week grid. */
interface SlotDrop {
  id: string;
  dayKey: string;
  laneId: LaneId;
  /** The time band; null for the repair visits that have only a day. */
  slot: DaySlot | null;
  items: Piece[];
}

interface WeekCell {
  day: Date;
  dayKey: string;
  isToday: boolean;
  /** True when this crew has a full-day booking here — Morning and Afternoon collapse into one row. */
  collapsed: boolean;
  /** The time bands, then the repair visits without one if there are any. */
  rows: SlotDrop[];
}

interface WeekLane {
  laneId: LaneId;
  /** The crew; null for the "no crew" lane. */
  crew: CrewLane | null;
  color: string;
  cells: WeekCell[];
}

/** What is dragged onto the calendar: an appointment to move, or a job to plan. */
type Draggable = Appointment | UnscheduledJob;
const isJob = (item: Draggable): item is UnscheduledJob => !('id' in item);

/** Whether the jobs to plan were open last time. */
const PLANNING_KEY = 'hvac-calendar-planning';

interface MonthCell {
  day: Date;
  dayKey: string;
  isToday: boolean;
  inMonth: boolean;
  items: Piece[];
}

@Component({
  selector: 'hvac-installation-calendar',
  imports: [
    AppointmentStatusComponent,
    AppointmentStatusMenuComponent,
    CalendarViewersComponent,
    DayOffNoteComponent,
    SelectablePipe,
    DatePipe,
    ReactiveFormsModule,
    CdkDropListGroup,
    CdkDropList,
    CdkDrag,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatFormFieldModule,
    MatSelectModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    RouterLink,
    TranslocoModule,
    UnscheduledJobsComponent,
  ],
  providers: [UnscheduledJobsStore],
  templateUrl: './installation-calendar.component.html',
  styleUrl: './installation-calendar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InstallationCalendarComponent {
  private appointmentsService = inject(AppointmentsService);
  private realtime = inject(CalendarRealtimeService);
  private dialog = inject(MatDialog);
  private prefs = inject(CalendarPrefsService);
  private lookups = inject(LookupsService);
  private snackbar = inject(SnackbarService);
  private scheduleConflicts = inject(ScheduleConflictsService);
  private transloco = inject(TranslocoService);
  private router = inject(Router);
  private daysOffService = inject(DaysOffService);
  private currentUser = inject(CurrentUserService);
  private destroyRef = inject(DestroyRef);
  protected readonly toPlan = inject(UnscheduledJobsStore);

  protected loading = signal(true);
  protected connected = this.realtime.connected;

  protected viewMode = signal<ViewMode>('week');
  /** Month cells are a fixed height; appointments past this count fold into a "+N" chip. */
  protected readonly monthChipLimit = 3;
  /** Reference day: the week grid shows its Mon–Sun; the month grid shows its whole month. */
  protected anchor = signal(startOfDay(new Date()));
  private appointments = signal<Appointment[]>([]);
  /** Ids with a reschedule request in flight — suppresses the realtime echo and marks the card. */
  protected pending = signal<ReadonlySet<number>>(new Set());

  protected allInstallers = signal<Installer[]>([]);
  protected readonly types: AppointmentType[] = ['Installation', 'Repair', 'Block'];
  /** What tells the other types from an installation, besides their colour. */
  protected readonly icons: Partial<Record<AppointmentType, string>> = {
    Repair: 'build',
    Block: 'event_busy',
  };
  protected typeFilter = new FormControl<AppointmentType | null>(null);
  protected installerFilter = new FormControl<number[]>([], { nonNullable: true });
  protected crewFilter = new FormControl<LaneId | null>(null);

  private readonly filterTick = signal(0);

  // ---- jobs to plan ----------------------------------------------------------
  /** Planning follows the API's SalesOrAdmin policy; the others see the calendar without the jobs to plan. */
  protected readonly canPlan = computed(() =>
    ['Admin', 'Sales'].includes(this.currentUser.role() ?? ''),
  );
  private readonly planningOpen = signal(localStorage.getItem(PLANNING_KEY) === '1');
  protected readonly planning = computed(() => this.canPlan() && this.planningOpen());

  // ---- visible period ------------------------------------------------------
  protected readonly range = computed(() => {
    const a = this.anchor();
    const weekStart = this.prefs.weekStart();
    if (this.viewMode() === 'week') {
      const start = startOfWeek(a, weekStart);
      return { start, end: addDays(start, 6) };
    }
    const first = new Date(a.getFullYear(), a.getMonth(), 1);
    const last = new Date(a.getFullYear(), a.getMonth() + 1, 0);
    return { start: startOfWeek(first, weekStart), end: addDays(startOfWeek(last, weekStart), 6) };
  });

  protected readonly gridDays = computed(() => {
    const { start, end } = this.range();
    const days: Date[] = [];
    for (let d = new Date(start); d <= end; d = addDays(d, 1)) {
      days.push(new Date(d));
    }
    return days;
  });

  protected readonly weekdayHeaders = computed(() => {
    const todayKey = dateKey(new Date());
    return this.gridDays()
      .slice(0, 7)
      .map((day) => ({ day, dayKey: dateKey(day), isToday: dateKey(day) === todayKey }));
  });

  // ---- crews / filtering -------------------------------------------------
  /** The stores whose appointments the calendar shows: the selected one, else all of the user's. */
  private readonly storesInView = computed(() => {
    const store = this.currentUser.currentStore();
    return store ? [store] : this.currentUser.stores();
  });
  protected readonly severalStores = computed(() => this.currentUser.listStores().length > 1);

  /** Crews of installers still working in the stores in view. */
  protected readonly crews = computed(() =>
    crewLanes(
      this.allInstallers(),
      this.storesInView().map((s) => s.id),
    ),
  );

  /** The installers the filter offers: those who work for a store in view. */
  protected readonly installersInView = computed(() => {
    const stores = new Set(this.storesInView().map((s) => s.id));
    return this.allInstallers().filter((i) => i.storeId === null || stores.has(i.storeId));
  });

  private readonly installerById = computed(
    () => new Map(this.allInstallers().map((i) => [i.id, i] as const)),
  );

  private readonly visibleAppointments = computed(() => {
    this.filterTick();
    const selected = new Set(this.installerFilter.value);
    const crew = this.crewFilter.value;
    const type = this.typeFilter.value;
    const items = this.appointments().filter((i) => type === null || i.type === type);
    if (selected.size === 0 && crew == null) return items;

    return items.filter((i) =>
      i.installers.some(
        (ins) =>
          (selected.size === 0 || selected.has(ins.id)) &&
          (crew == null || this.crewLaneOf(ins.id, i)?.id === crew),
      ),
    );
  });

  // ---- days off ----------------------------------------------------------
  /** Beside the plan: without an answer the calendar shows none, and the server still asks before booking on one. */
  private readonly daysOff = toSignal(
    toObservable(this.range).pipe(
      switchMap(({ start, end }) =>
        this.daysOffService
          .calendar(toLocalDateTimeIso(start), toLocalDateTimeIso(end))
          .pipe(catchError(() => of<DayOff[]>([]))),
      ),
    ),
    { initialValue: [] },
  );

  /** The closed days, and the leave of whom the stores in view and the filters show. */
  protected readonly offByDay = computed(() => {
    this.filterTick();
    const selected = this.installerFilter.value;
    const crew = this.crews().find((c) => c.id === this.crewFilter.value);
    const shown = new Set(
      this.installersInView()
        .filter((i) => selected.length === 0 || selected.includes(i.id))
        .filter(
          (i) =>
            !crew ||
            (i.crew === crew.crew &&
              (crew.storeId === null || i.storeId === null || i.storeId === crew.storeId)),
        )
        .map((i) => i.id),
    );
    return offByDay(
      this.daysOff().filter((d) => d.installerId === null || shown.has(d.installerId)),
    );
  });

  /** What to show on each day (`yyyy-MM-dd`), by time. */
  private readonly piecesByDay = computed(() => {
    const byDay = new Map<string, Piece[]>();
    for (const item of this.visibleAppointments()) {
      daysOf(item).forEach(({ day, slot }, i, all) => {
        const pieces = byDay.get(day) ?? [];
        pieces.push({ item, slot, day: i + 1, days: all.length });
        byDay.set(day, pieces);
      });
    }
    byDay.forEach((pieces) => pieces.sort(byTime));
    return byDay;
  });

  // ---- week grid (crews as rows, days as columns) ----------------------
  protected readonly weekLanes = computed<WeekLane[]>(() => {
    if (this.viewMode() !== 'week') return [];
    const pieces = this.piecesByDay();
    const todayKey = dateKey(new Date());
    const days = this.gridDays();

    const crewFilter = this.crewFilter.value;
    const crews: (CrewLane | null)[] =
      crewFilter != null
        ? this.crews().filter((c) => c.id === crewFilter)
        : [...this.crews(), null];

    return crews.map((crew) => {
      const laneId = crew?.id ?? NO_CREW;
      return {
        laneId,
        crew,
        color: this.laneColor(laneId),
        cells: days.map((day) => {
          const dayKey = dateKey(day);
          const cellItems = (pieces.get(dayKey) ?? []).filter(
            (p) => this.laneOf(p.item) === laneId,
          );
          const visits = cellItems.filter((i) => i.slot === null);
          const collapsed = cellItems.some((i) => i.slot === 'FullDay');
          const rows: SlotDrop[] = collapsed
            ? [
                this.slotDrop(
                  dayKey,
                  laneId,
                  'FullDay',
                  cellItems.filter((i) => i.slot !== null),
                ),
              ]
            : HALF_DAY_SLOTS.map((slot) =>
                this.slotDrop(
                  dayKey,
                  laneId,
                  slot,
                  cellItems.filter((i) => i.slot === slot),
                ),
              );
          if (visits.length) rows.push(this.slotDrop(dayKey, laneId, null, visits));
          return { day, dayKey, isToday: dayKey === todayKey, collapsed, rows };
        }),
      };
    });
  });

  // ---- month grid (one cell per day) -----------------------------------
  protected readonly monthWeeks = computed<MonthCell[][]>(() => {
    if (this.viewMode() !== 'month') return [];
    const pieces = this.piecesByDay();
    const todayKey = dateKey(new Date());
    const anchorMonth = this.anchor().getMonth();

    const cells = this.gridDays().map((day) => {
      const dayKey = dateKey(day);
      return {
        day,
        dayKey,
        isToday: dayKey === todayKey,
        inMonth: day.getMonth() === anchorMonth,
        items: pieces.get(dayKey) ?? [],
      };
    });

    const weeks: MonthCell[][] = [];
    for (let i = 0; i < cells.length; i += 7) weeks.push(cells.slice(i, i + 7));
    return weeks;
  });

  protected readonly totalVisible = computed(() => {
    const pieces = this.piecesByDay();
    return new Set(
      this.gridDays().flatMap((day) => (pieces.get(dateKey(day)) ?? []).map((p) => p.item.id)),
    ).size;
  });

  constructor() {
    this.lookups.getInstallers().subscribe((list) => this.allInstallers.set(list));

    merge(
      this.typeFilter.valueChanges,
      this.installerFilter.valueChanges,
      this.crewFilter.valueChanges,
    )
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.filterTick.update((n) => n + 1));

    this.realtime.changed$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((updated) => {
      this.toPlan.planned(updated);
      this.refreshToPlan();
      if (this.pending().has(updated.id)) return;
      this.upsert(updated);
    });
    this.realtime.deleted$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((id) => {
      this.appointments.update((list) => list.filter((i) => i.id !== id));
      this.refreshToPlan(); // its job may have nothing booked any more
    });
    this.typeFilter.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((type) => {
      if (this.canPlan()) this.toPlan.ofType(type === 'Block' ? null : type);
    });

    void this.realtime.connect();
    this.destroyRef.onDestroy(() => void this.realtime.disconnect());

    this.reload();
    if (this.canPlan()) this.toPlan.load();
  }

  protected togglePlanning(): void {
    this.planningOpen.update((open) => !open);
    localStorage.setItem(PLANNING_KEY, this.planningOpen() ? '1' : '0');
  }

  private refreshToPlan(): void {
    if (this.canPlan()) this.toPlan.refresh();
  }

  // ---- navigation -------------------------------------------------------
  protected setView(mode: ViewMode): void {
    if (mode === this.viewMode()) return;
    this.viewMode.set(mode);
    this.reload();
  }

  protected shift(delta: number): void {
    this.anchor.update((d) =>
      this.viewMode() === 'week'
        ? addDays(d, delta * 7)
        : new Date(d.getFullYear(), d.getMonth() + delta, 1),
    );
    this.reload();
  }

  protected goToday(): void {
    this.anchor.set(startOfDay(new Date()));
    this.reload();
  }

  protected clearFilters(): void {
    this.typeFilter.setValue(null);
    this.installerFilter.setValue([]);
    this.crewFilter.setValue(null);
  }

  // ---- cards ---------------------------------------------------------
  /** Whose job it is, or what the time is reserved for. */
  protected titleOf(item: Appointment): string {
    return (item.type === 'Block' ? item.notes : item.clientName) ?? '';
  }

  protected crewLabel(item: Appointment): string {
    return item.installers.map((i) => i.name).join(', ');
  }

  /** First letter of the localised slot name, for the compact month chips. */
  protected slotInitial(slot: DaySlot): string {
    return this.transloco
      .translate('installations.slots.' + slot)
      .charAt(0)
      .toUpperCase();
  }

  /** Full text for a month chip whose title is ellipsised in the fixed-height cell. */
  protected chipTooltip({ item, day, days }: Piece): string {
    const which =
      days > 1
        ? `\n${this.transloco.translate('installations.calendar.dayOf', { n: day, count: days })}`
        : '';
    const crew = this.crewLabel(item) || this.transloco.translate('installations.calendar.noCrew');
    const city = item.city ? ` · ${item.city}` : '';
    return `${this.titleOf(item)} · ${this.jobName(item)}${city}\n${crew}${which}`;
  }

  /** "Installation 12/1", "Repair visit #45", "Reserved time". */
  private jobName(item: Appointment): string {
    return item.type === 'Block'
      ? this.transloco.translate('installations.calendar.reserved.title')
      : this.transloco.translate('scheduleConflicts.' + item.type, { reference: item.reference });
  }

  /** Lists the appointments a day cell had to hide behind its "+N" chip. */
  protected moreTooltip(cell: MonthCell): string {
    return cell.items
      .slice(this.monthChipLimit)
      .map(
        ({ item, slot }) =>
          `${slot ? this.slotInitial(slot) + ' · ' : ''}${this.titleOf(item)} · ${this.jobName(item)}`,
      )
      .join('\n');
  }

  /** Jump from a month cell into that day's week view. */
  protected openDay(day: Date): void {
    this.anchor.set(startOfDay(day));
    if (this.viewMode() !== 'week') this.viewMode.set('week');
    this.reload();
  }

  protected cardColor(item: Appointment): string {
    return this.laneColor(this.laneOf(item));
  }

  /** The installation, the repair a visit is for, or what the time is reserved for. */
  protected openDetail(item: Appointment): void {
    if (item.type === 'Block') return this.openBlock(item);
    this.router.navigate(
      item.type === 'Repair' ? ['/repairs', item.jobId] : ['/installations', item.id],
    );
  }

  protected readonly isOver = isOver;

  /** What was not done puts its job back among those to plan. */
  protected onStatus(saved: Appointment): void {
    this.upsert(saved);
    this.refreshToPlan();
  }

  protected openNew(): void {
    this.router.navigate(['/installations', 'new']);
  }

  protected openList(): void {
    this.router.navigate(['/installations', 'list']);
  }

  // ---- drag & drop -------------------------------------------------
  /** The band of the repair visits takes no installation: that needs a time of day. */
  protected canEnter = (drag: CdkDrag<Draggable>, drop: CdkDropList<SlotDrop>): boolean =>
    drop.data.slot !== null || drag.data.type === 'Repair';

  /**
   * Week grid: a drop retargets day + time band + crew (a repair visit: one installer); longer work keeps its
   * length. A job to plan is booked there.
   */
  protected onWeekDrop(event: CdkDragDrop<SlotDrop>): void {
    if (event.previousContainer === event.container) return;
    const item = event.item.data as Draggable;
    const target = event.container.data;
    const visit = item.type === 'Repair';
    // "Full day" is all a crew's cell offers once it is out for the day: a visit there keeps its own time.
    const slot =
      visit && target.slot === 'FullDay' ? (isJob(item) ? null : item.slot) : target.slot;

    const crew = this.crews().find((c) => c.id === target.laneId);
    if (crew && laneOfCrew(this.crews(), crew.crew, item.storeId) !== crew) {
      this.snackbar.error(this.transloco.translate('installations.calendar.crewOfAnotherStore'));
      return;
    }
    if (isJob(item)) {
      const members = crew ? membersOfCrew(this.allInstallers(), crew.crew, item.storeId) : [];
      const people =
        visit && members.length > 1 ? this.chooseInstaller(item, members) : of(members);
      // From the time band it was dropped on, for as long as its quote makes it.
      const plan =
        slot && !visit ? lasting(slot, item.estimatedHalfDays) : { slot, halfDays: null };
      const longer = plan.halfDays !== null || plan.slot !== slot;
      people.subscribe((ids) =>
        this.scheduleJob(
          item,
          { day: target.dayKey, ...plan, installerIds: ids },
          longer ? item.estimatedHalfDays : null,
        ),
      );
      return;
    }
    // Another day or time in the same row keeps whoever is on the job; another row puts its crew on it.
    const sameCrew = !crew || this.laneOf(item) === crew.id;
    if (item.date.slice(0, 10) === target.dayKey && item.slot === slot && sameCrew) {
      return;
    }

    const members = sameCrew
      ? item.installers.map((i) => i.id)
      : membersOfCrew(this.allInstallers(), crew.crew, item.storeId);
    if (item.type === 'Block' && !sameCrew && members.length > 1) {
      // Seldom the whole crew's time: asks whose, with everyone chosen.
      return this.openBlock({ ...item, ...this.movedTo(item, target.dayKey, slot, members) });
    }
    const people = visit && members.length > 1 ? this.chooseInstaller(item, members) : of(members);
    people.subscribe((ids) => this.reschedule(item, target.dayKey, slot, ids));
  }

  /** One installer goes on a repair visit: asks which of a crew. Emits nothing when the planner leaves it. */
  private chooseInstaller(visit: Draggable, crew: number[]): Observable<number[]> {
    return this.dialog
      .open(VisitInstallerDialogComponent, {
        data: { visit, installers: this.summariesFor(crew, []) },
        width: '360px',
      })
      .afterClosed()
      .pipe(filter((ids): ids is number[] => Array.isArray(ids)));
  }

  /** Month grid: a drop moves the day only; time band and crew are kept. A job to plan asks for them. */
  protected onMonthDrop(event: CdkDragDrop<MonthCell>): void {
    if (event.previousContainer === event.container) return;
    const item = event.item.data as Draggable;
    const { day, dayKey } = event.container.data;
    if (isJob(item)) return this.askSchedule(item, day);
    if (item.date.slice(0, 10) === dayKey) return;

    this.reschedule(
      item,
      dayKey,
      item.slot,
      item.installers.map((i) => i.id),
    );
  }

  /** Plans a job without dragging it to a crew: asks when and who. */
  protected askSchedule(job: UnscheduledJob, day: Date | null = null): void {
    this.dialog
      .open<ScheduleJobDialogComponent, ScheduleJobData, JobPlan>(ScheduleJobDialogComponent, {
        data: { job, day, installers: this.allInstallers() },
        width: '420px',
      })
      .afterClosed()
      .pipe(filter((plan): plan is JobPlan => !!plan))
      .subscribe((plan) => this.scheduleJob(job, plan));
  }

  /** `stretchedTo`: the half-days it lasts by its quote, when that is more than the planner asked for. */
  private scheduleJob(
    job: UnscheduledJob,
    { day, slot, halfDays, installerIds }: JobPlan,
    stretchedTo: number | null = null,
  ): void {
    this.toPlan.saving.set(job);
    this.scheduleConflicts
      .confirming((acceptConflicts) =>
        this.appointmentsService.schedule({
          type: job.type,
          jobId: job.jobId,
          date: `${day}T00:00:00`,
          slot,
          halfDays: halfDays ?? null,
          installerIds,
          notes: null,
          acceptConflicts,
        }),
      )
      .subscribe({
        next: (planned) => {
          this.toPlan.saving.set(null);
          if (!planned) return; // the planner left the crew's other booking alone
          this.upsert(planned);
          this.toPlan.planned(planned);
          this.toPlan.refresh();
          const length = stretchedTo && lengthInWords(stretchedTo);
          this.snackbar.success(
            length
              ? this.transloco.translate('installations.calendar.jobs.scheduledFor', {
                  client: job.clientName,
                  length: this.transloco.translate(length.key, length.params),
                })
              : this.transloco.translate('installations.calendar.jobs.scheduled', {
                  client: job.clientName,
                }),
          );
        },
        error: (err: HttpErrorResponse) => {
          this.toPlan.saving.set(null);
          this.toPlan.refresh(); // someone else may have planned it
          this.snackbar.error(
            err.status === 400 && err.error?.detail
              ? err.error.detail
              : this.transloco.translate('installations.calendar.jobs.scheduleError'),
          );
        },
      });
  }

  private reschedule(
    item: Appointment,
    dayKey: string,
    slot: DaySlot | null,
    installerIds: number[],
  ): void {
    this.upsert({ ...item, ...this.movedTo(item, dayKey, slot, installerIds) });
    this.markPending(item.id, true);

    const request: RescheduleAppointmentRequest = {
      date: `${dayKey}T00:00:00`,
      slot,
      installerIds,
      rowVersion: item.rowVersion,
    };

    this.scheduleConflicts
      .confirming((acceptConflicts) =>
        this.appointmentsService.reschedule(item.id, { ...request, acceptConflicts }),
      )
      .subscribe({
        next: (saved) => {
          this.markPending(item.id, false);
          this.upsert(saved ?? item); // null: the planner left the crew's other booking alone
        },
        error: (err: HttpErrorResponse) => {
          this.markPending(item.id, false);
          this.upsert(item); // revert the optimistic move

          if (err.status === 409) {
            this.snackbar.error(this.transloco.translate('installations.calendar.conflict'));
            this.reload();
          } else if (err.status === 400 && err.error?.detail) {
            this.snackbar.error(err.error.detail);
          } else {
            this.snackbar.error(this.transloco.translate('installations.calendar.moveError'));
          }
        },
      });
  }

  /** Longer work that starts in the morning takes the whole day. */
  private movedTo(item: Appointment, dayKey: string, slot: DaySlot | null, installerIds: number[]) {
    return {
      date: `${dayKey}T00:00:00`,
      slot: slot && startingSlot(slot, item.halfDays),
      installers: this.summariesFor(installerIds, item.installers),
    };
  }

  // ---- reserved time -------------------------------------------------
  /** Reserves time without a job, in the store in view: with several in view the planner chooses one first. */
  protected reserve(): void {
    if (this.severalStores()) {
      this.snackbar.error(this.transloco.translate('installations.calendar.reserved.chooseStore'));
      return;
    }
    this.openBlock(null);
  }

  private openBlock(block: Appointment | null): void {
    this.dialog
      .open<TimeBlockDialogComponent, TimeBlockData, TimeBlockOutcome>(TimeBlockDialogComponent, {
        data: {
          block,
          storeId: block?.storeId ?? this.storesInView()[0]?.id ?? null,
          installers: this.allInstallers(),
          editable: this.canPlan(),
        },
        width: '420px',
      })
      .afterClosed()
      .subscribe((outcome) => {
        if (!outcome) return;
        if (outcome === 'outdated') {
          this.snackbar.error(this.transloco.translate('installations.calendar.conflict'));
          this.reload();
        } else if ('saved' in outcome) {
          this.upsert(outcome.saved);
        } else {
          this.appointments.update((list) => list.filter((i) => i.id !== outcome.removed));
        }
      });
  }

  // ---- internals -------------------------------------------------
  protected reload(): void {
    const { start, end } = this.range();
    this.loading.set(true);
    this.appointmentsService
      .calendar(toLocalDateTimeIso(start), toLocalDateTimeIso(end))
      .subscribe({
        next: (list) => {
          this.appointments.set(list);
          this.loading.set(false);
        },
        error: () => this.loading.set(false),
      });
  }

  private slotDrop(dayKey: string, laneId: LaneId, slot: DaySlot | null, items: Piece[]): SlotDrop {
    return { id: `${dayKey}::${laneId}::${slot ?? 'visits'}`, dayKey, laneId, slot, items };
  }

  /**
   * Lane bucket for an appointment: the (lowest) crew among its installers, else the "no crew" lane,
   * where the appointments of a crew gone since stay in view.
   */
  private laneOf(item: Appointment): LaneId {
    const lanes = item.installers
      .map((i) => this.crewLaneOf(i.id, item))
      .filter((lane) => lane !== undefined)
      .sort((a, b) => a.crew - b.crew);
    return lanes[0]?.id ?? NO_CREW;
  }

  /**
   * The lane of an installer's crew on an appointment, by the appointment's store. None for someone
   * who has moved to another store since: their number is a crew of that store now.
   */
  private crewLaneOf(installerId: number, item: Appointment): CrewLane | undefined {
    const installer = this.installerById().get(installerId);
    if (!installer?.crew || (installer.storeId ?? item.storeId) !== item.storeId) {
      return undefined;
    }
    return laneOfCrew(this.crews(), installer.crew, item.storeId);
  }

  /** The name of a crew's store, where the calendar mixes several. */
  protected crewStore(crew: CrewLane): string | null {
    return this.severalStores()
      ? (this.storesInView().find((s) => s.id === crew.storeId)?.name ?? null)
      : null;
  }

  private laneColor(laneId: LaneId): string {
    const crew = this.crews().find((c) => c.id === laneId);
    return crew ? CREW_COLORS[(crew.crew - 1) % CREW_COLORS.length] : 'var(--mat-sys-outline)';
  }

  private summariesFor(ids: number[], fallback: InstallerSummary[]): InstallerSummary[] {
    if (ids.length === 0) return fallback;
    const nameById = new Map(this.allInstallers().map((i) => [i.id, i.name]));
    return ids.map((id) => ({ id, name: nameById.get(id) ?? '' }));
  }

  private upsert(item: Appointment): void {
    this.appointments.update((list) => {
      const idx = list.findIndex((i) => i.id === item.id);
      if (idx === -1) return [...list, item];
      const next = [...list];
      next[idx] = item;
      return next;
    });
  }

  private markPending(id: number, on: boolean): void {
    this.pending.update((set) => {
      const next = new Set(set);
      if (on) next.add(id);
      else next.delete(id);
      return next;
    });
  }
}

function startOfDay(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate());
}

function startOfWeek(date: Date, weekStart: number): Date {
  const d = startOfDay(date);
  const offset = (d.getDay() - weekStart + 7) % 7;
  d.setDate(d.getDate() - offset);
  return d;
}

function addDays(date: Date, days: number): Date {
  const d = new Date(date);
  d.setDate(d.getDate() + days);
  return d;
}

function dateKey(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}
