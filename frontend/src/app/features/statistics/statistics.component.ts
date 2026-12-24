import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { CalendarPrefsService } from '../../core/services/calendar-prefs.service';
import { DashboardService, startOfWeek } from '../../core/services/dashboard.service';
import { exportFile } from '../../shared/data-table/table-export';
import { toLocalDateIso } from '../../core/utils/date.util';
import { reportRows, reportSnapshot, ReportSnapshot } from './report';
import { Subject, catchError, map, of, switchMap } from 'rxjs';
import { SalesReportComponent } from './sales-report.component';

@Component({
  selector: 'hvac-statistics',
  imports: [DatePipe, MatButtonModule, TranslocoModule, SalesReportComponent],
  templateUrl: './statistics.component.html',
  styleUrl: './statistics.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatisticsComponent {
  private dashboard = inject(DashboardService);
  private prefs = inject(CalendarPrefsService);
  private transloco = inject(TranslocoService);
  private requests = new Subject<Date>();

  protected week = signal(startOfWeek(new Date(), this.prefs.weekStart()));
  protected weekEnd = computed(() => {
    const end = new Date(this.week());
    end.setDate(end.getDate() + 6);
    return end;
  });
  protected report = signal<ReportSnapshot | null>(null);
  protected loading = signal(true);
  protected failed = signal(false);

  constructor() {
    this.requests
      .pipe(
        switchMap((week) =>
          this.dashboard.get(week).pipe(
            map(reportSnapshot),
            catchError(() => of(null)),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((report) => {
        this.report.set(report);
        this.failed.set(report === null);
        this.loading.set(false);
      });
    this.load();
  }

  protected moveWeek(delta: number): void {
    const week = new Date(this.week());
    week.setDate(week.getDate() + delta * 7);
    this.week.set(week);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.report.set(null);
    this.requests.next(this.week());
  }

  protected async download(): Promise<void> {
    const report = this.report();
    if (!report) return;
    const filename = 'statistics-' + toLocalDateIso(this.week()) + '.csv';
    const blob = await exportFile(
      reportRows(report, (key) => this.transloco.translate(key)),
      'csv',
    );
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = filename;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
