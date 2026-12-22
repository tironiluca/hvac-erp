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
  protected readonly columns = computed(() => {
    const groups = new Map<number | null, Installer[]>([[null, []]]);
    for (const installer of this.installers()) {
      const crew = installer.crew ?? null;
      if (!groups.has(crew)) groups.set(crew, []);
      groups.get(crew)!.push(installer);
    }
    return [...groups]
      .sort(([a], [b]) => (a ?? 0) - (b ?? 0))
      .map(([crew, installers]) => ({ crew, installers }));
  });
  protected readonly nextCrew = computed(() => {
    const used = new Set(this.columns().map((column) => column.crew));
    for (let crew = 1; crew <= MAX_CREW; crew++) {
      if (!used.has(crew)) return crew;
    }
    return null;
  });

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
