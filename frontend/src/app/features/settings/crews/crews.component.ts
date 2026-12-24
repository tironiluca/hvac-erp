import { CdkDrag, CdkDragHandle, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { finalize } from 'rxjs';
import { Installer, MAX_CREW } from '../../../core/models/lookup.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

interface CrewColumn {
  crew: number | null;
  installers: Installer[];
}

/** One column per crew, by number, after the one of who has none. */
function crewColumns(installers: readonly Installer[]): CrewColumn[] {
  const groups = new Map<number | null, Installer[]>([[null, []]]);
  for (const installer of installers) {
    const crew = installer.crew ?? null;
    if (!groups.has(crew)) groups.set(crew, []);
    groups.get(crew)!.push(installer);
  }
  return [...groups]
    .sort(([a], [b]) => (a ?? 0) - (b ?? 0))
    .map(([crew, rows]) => ({ crew, installers: rows }));
}

/** The lowest crew number free, for a new crew; null when all are taken. */
function nextCrew(columns: readonly CrewColumn[]): number | null {
  const used = new Set(columns.map((column) => column.crew));
  for (let crew = 1; crew <= MAX_CREW; crew++) {
    if (!used.has(crew)) return crew;
  }
  return null;
}

@Component({
  selector: 'hvac-crews',
  imports: [
    CdkDrag,
    CdkDragHandle,
    CdkDropList,
    CdkDropListGroup,
    MatButtonModule,
    MatIconModule,
    MatMenuModule,
    TranslocoModule,
  ],
  templateUrl: './crews.component.html',
  styleUrl: './crews.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CrewsComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly lookups = inject(LookupsService);
  private readonly lists = inject(ReferenceListsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly i18n = inject(TranslocoService);
  private readonly installers = signal<Installer[]>([]);
  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly saving = signal(false);
  /**
   * The crews, apart for every store and for each store with installers of its own: a crew number
   * belongs to a store, and moving a card changes the crew only.
   */
  protected readonly boards = computed(() => {
    const byStore = new Map<number | null, Installer[]>();
    for (const installer of this.installers()) {
      const rows = byStore.get(installer.storeId) ?? [];
      byStore.set(installer.storeId, [...rows, installer]);
    }
    if (byStore.size === 0) byStore.set(null, []);
    return [...byStore]
      .map(([storeId, rows]) => {
        const columns = crewColumns(rows);
        return {
          storeId,
          storeName: rows[0]?.storeName ?? null,
          columns,
          nextCrew: nextCrew(columns),
        };
      })
      .sort((a, b) => (a.storeName ?? '').localeCompare(b.storeName ?? ''));
  });
  /** Whether the boards need their store's name: not while everybody works for every store. */
  protected readonly byStore = computed(() => this.boards().some((b) => b.storeId !== null));

  constructor() {
    this.load();
  }

  load(): void {
    this.status.set('loading');
    this.lookups.getInstallers().subscribe({
      next: (installers) => {
        this.installers.set(installers.filter((installer) => installer.active));
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  move(installer: Installer, crew: number | null, restoreFocus = false): void {
    if (this.saving() || (installer.crew ?? null) === crew) return;
    this.saving.set(true);
    this.lists
      .setInstallerCrew(installer.id, crew)
      .pipe(
        finalize(() => {
          this.saving.set(false);
          if (restoreFocus) {
            afterNextRender(
              () => {
                this.host.nativeElement
                  .querySelector<HTMLButtonElement>(`[data-move-id="${installer.id}"]`)
                  ?.focus();
              },
              { injector: this.injector },
            );
          }
        }),
      )
      .subscribe({
        next: (saved) => {
          this.installers.update((rows) => rows.map((row) => (row.id === saved.id ? saved : row)));
          this.snackbar.success(this.i18n.translate('crews.moved', { name: saved.name }));
        },
        error: (error) => {
          const message = apiErrorMessage(error, this.i18n.translate('crews.error'));
          if (message) this.snackbar.error(message);
        },
      });
  }
}
