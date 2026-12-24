import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { AuthService } from '../../../core/services/auth.service';
import { CalendarRealtimeService } from '../../../core/services/calendar-realtime.service';

/** Who else has the calendar open (SignalR presence); nothing when nobody has. */
@Component({
  selector: 'hvac-calendar-viewers',
  imports: [MatIconModule, MatTooltipModule, TranslocoModule],
  template: `
    @if (viewers().length) {
      <p class="viewers" [matTooltip]="names()">
        <mat-icon>visibility</mat-icon>
        <span>{{ 'installations.calendar.alsoHere' | transloco }}</span>
        <span class="viewers__avatars">
          @for (v of viewers().slice(0, 5); track v.id) {
            <span class="viewers__avatar" [matTooltip]="v.name">{{ initials(v.name) }}</span>
          }
          @if (viewers().length > 5) {
            <span class="viewers__avatar viewers__avatar--more">+{{ viewers().length - 5 }}</span>
          }
        </span>
      </p>
    }
  `,
  styles: `
    .viewers {
      display: inline-flex;
      align-items: center;
      gap: 8px;
      margin: 8px 0 0;
      padding: 4px 10px 4px 8px;
      border-radius: 999px;
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
      font: var(--mat-sys-label-medium);
    }

    mat-icon {
      font-size: 18px;
      width: 18px;
      height: 18px;
    }

    .viewers__avatars {
      display: inline-flex;
      padding-left: 6px;
    }

    .viewers__avatar {
      display: grid;
      place-items: center;
      width: 24px;
      height: 24px;
      margin-left: -6px;
      border-radius: 50%;
      border: 2px solid var(--mat-sys-surface);
      background: var(--mat-sys-primary);
      color: var(--mat-sys-on-primary);
      font-size: 10px;
      font-weight: 600;
      letter-spacing: 0.02em;
    }

    .viewers__avatar--more {
      background: var(--mat-sys-surface-variant);
      color: var(--mat-sys-on-surface-variant);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CalendarViewersComponent {
  private auth = inject(AuthService);
  private realtime = inject(CalendarRealtimeService);

  protected readonly viewers = computed(() => {
    const me = this.auth.currentUser()?.id;
    return this.realtime
      .presence()
      .filter((v) => v.id !== me)
      .map((v) => ({
        id: v.id,
        name: v.name.includes('@') ? v.name.slice(0, v.name.indexOf('@')) : v.name,
      }));
  });

  protected readonly names = computed(() =>
    this.viewers()
      .map((v) => v.name)
      .join(', '),
  );

  protected initials(name: string): string {
    const parts = name.split(/[\s.]+/).filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '?';
  }
}
