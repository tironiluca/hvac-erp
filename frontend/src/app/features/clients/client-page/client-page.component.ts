import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { joinDetails } from '../../../core/layout/compact-layout';
import {
  ClientAppointment,
  ClientDocument,
  ClientFGasRecord,
  ClientOverview,
} from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { RepairsService } from '../../../core/services/repairs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { toLocalDateIso } from '../../../core/utils/date.util';
import { DocumentUrl, openDocument } from '../../../core/utils/open-document';
import { quoteLabel, quoteStatusKey } from '../../quotes/quote-display';
import { repairStatusColorClass } from '../../repairs/repair-status';
import {
  ClientFormDialogComponent,
  ClientFormDialogData,
} from '../client-form-dialog/client-form-dialog.component';
import { RecordPanelComponent, RecordRowDirective } from './record-panel.component';
import { AppointmentStatusComponent } from '../../../shared/appointment-status/appointment-status.component';
import { daysOf } from '../../../shared/planned-time/planned-time';
import { UntilComponent } from '../../../shared/planned-time/until.component';

type LoadState = 'loading' | 'ready' | 'missing' | 'failed';

/** An appointment with whether it is still to come, or going on (today included). */
export type AppointmentRow = ClientAppointment & { upcoming: boolean };

/**
 * The coming appointments, the next one first, then the past ones, the last one first. The API sends
 * them latest first; `today` is a calendar day (`yyyy-MM-dd`), as the appointments' dates are.
 */
export function orderAppointments(
  appointments: readonly ClientAppointment[],
  today: string,
): AppointmentRow[] {
  const rows = appointments.map((a) => ({ ...a, upcoming: daysOf(a).at(-1)!.day >= today }));
  return [...rows.filter((a) => a.upcoming).reverse(), ...rows.filter((a) => !a.upcoming)];
}

/** A street and a city on one line, with whichever is known. */
function place(address: string | null, city: string | null): string {
  return [address, city].filter((part) => part?.trim()).join(', ');
}

/**
 * A client's page (`/clients/:id`): who they are and everything done for them — appointments, quotes,
 * repairs, F-Gas records and documents — with the way to edit them or start a quote or a repair.
 */
@Component({
  selector: 'hvac-client-page',
  imports: [
    AppointmentStatusComponent,
    DatePipe,
    DecimalPipe,
    MatButtonModule,
    MatChipsModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    RecordPanelComponent,
    RecordRowDirective,
    RouterLink,
    TranslocoModule,
    UntilComponent,
  ],
  templateUrl: './client-page.component.html',
  styleUrl: './client-page.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientPageComponent {
  private readonly clientsService = inject(ClientsService);
  private readonly quotesService = inject(QuotesService);
  private readonly repairsService = inject(RepairsService);
  private readonly installationsService = inject(InstallationsService);
  private readonly currentUser = inject(CurrentUserService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  private readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));

  protected readonly state = signal<LoadState>('loading');
  protected readonly overview = signal<ClientOverview | null>(null);
  protected readonly appointments = computed(() =>
    orderAppointments(this.overview()?.appointments.items ?? [], toLocalDateIso(new Date())),
  );
  /** Editing the client and starting a quote or a repair follow the API's SalesOrAdmin policy. */
  protected readonly canEdit = computed(() => {
    const role = this.currentUser.role();
    return role === 'Admin' || role === 'Sales';
  });

  protected readonly joinDetails = joinDetails;
  protected readonly place = place;
  protected readonly quoteLabel = quoteLabel;
  protected readonly quoteStatusKey = quoteStatusKey;
  protected readonly repairStatusColorClass = repairStatusColorClass;

  constructor() {
    this.load();
  }

  protected edit(): void {
    const client = this.overview()?.client;
    if (!client) return;
    this.dialog
      .open<ClientFormDialogComponent, ClientFormDialogData>(ClientFormDialogComponent, {
        data: { client },
      })
      .afterClosed()
      .subscribe((result) => {
        // The dialog answers the saved client, or `true` once an Admin deleted it.
        if (result === true) {
          this.router.navigate(['/clients']);
        } else if (result) {
          this.load();
        }
      });
  }

  protected appointmentLink(a: ClientAppointment): (string | number)[] {
    return [a.kind === 'Installation' ? '/installations' : '/repairs', a.recordId];
  }

  protected fgasLink(record: ClientFGasRecord): (string | number)[] {
    return record.quoteId ? ['/quotes', record.quoteId] : ['/repairs', record.repairId!];
  }

  /** Opens a document through its record's endpoint, which issues the short-lived link. */
  protected open(doc: ClientDocument): void {
    openDocument(this.documentLink(doc), () =>
      this.snackbar.error(this.transloco.translate('common.documentError')),
    );
  }

  private documentLink(doc: ClientDocument): Observable<DocumentUrl> {
    switch (doc.kind) {
      case 'QuotePdf':
        return this.quotesService.getPdfUrl(doc.recordId);
      case 'QuoteAttachment':
        return this.quotesService.getAttachmentUrl(doc.recordId, doc.attachmentId!);
      case 'InstallationPdf':
        return this.installationsService.getPdfUrl(doc.recordId);
      case 'RepairPdf':
        return this.repairsService.getPdfUrl(doc.recordId);
    }
  }

  private load(): void {
    this.clientsService.getOverview(this.id).subscribe({
      next: (overview) => {
        this.overview.set(overview);
        this.state.set('ready');
      },
      error: (err: HttpErrorResponse) => this.state.set(err.status === 404 ? 'missing' : 'failed'),
    });
  }
}
