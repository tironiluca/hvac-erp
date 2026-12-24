import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Params, RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { AttentionKind } from '../../models/dashboard.model';
import { DashboardService } from '../../services/dashboard.service';

/** Where the records behind each count are listed. */
const LISTS: Record<AttentionKind, { route: string; params: Params }> = {
  IdleQuotes: { route: '/quotes', params: { attention: 'IdleQuotes' } },
  OverdueFollowUps: { route: '/quotes', params: { attention: 'OverdueFollowUps' } },
  LateInstallations: { route: '/installations/list', params: { attention: 'LateInstallations' } },
  LateVisits: { route: '/repairs', params: { attention: 'LateVisits' } },
  FailedExports: { route: '/settings/company/erp-exports', params: { show: 'Failed' } },
  StalledExports: { route: '/settings/company/erp-exports', params: { show: 'Stalled' } },
};

/** What needs someone to step in, by kind: how many, and a link to the list of them. */
@Component({
  selector: 'hvac-attention-panel',
  imports: [MatIconModule, MatProgressSpinnerModule, RouterLink, TranslocoModule],
  template: `
    <h2 class="hvac-card__title">{{ 'attention.title' | transloco }}</h2>
    @if (attention.error()) {
      <p class="attention__note" role="alert">{{ 'attention.loadError' | transloco }}</p>
    } @else if (!attention.hasValue()) {
      <mat-spinner [attr.aria-label]="'common.loading' | transloco" diameter="24" />
    } @else if (found().length === 0) {
      <p class="attention__note">{{ 'attention.nothing' | transloco }}</p>
    } @else {
      <ul class="attention__list">
        @for (a of found(); track a.kind) {
          <li>
            <a [routerLink]="a.route" [queryParams]="a.params">
              <span class="attention__count">{{ a.count }}</span>
              <span>{{
                (a.limit === null ? 'attention.kinds.' : 'attention.after.') + a.kind
                  | transloco: { limit: a.limit }
              }}</span>
              <mat-icon>chevron_right</mat-icon>
            </a>
          </li>
        }
      </ul>
    }
  `,
  styles: `
    .attention__note {
      margin: 8px 0;
      color: var(--mat-sys-on-surface-variant);
    }

    .attention__list {
      list-style: none;
      margin: 0;
      padding: 0;

      li + li {
        border-top: 1px solid var(--mat-sys-outline-variant);
      }

      a {
        display: grid;
        grid-template-columns: auto 1fr auto;
        gap: 12px;
        align-items: center;
        padding: 10px 4px;
        border-radius: 8px;
        color: inherit;
        text-decoration: none;

        &:hover {
          background: var(--mat-sys-surface-container-high);
        }
      }

      mat-icon {
        color: var(--mat-sys-on-surface-variant);
      }
    }

    .attention__count {
      min-width: 2ch;
      color: var(--mat-sys-error);
      font: var(--mat-sys-title-medium);
      font-variant-numeric: tabular-nums;
      text-align: end;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AttentionPanelComponent {
  private readonly dashboard = inject(DashboardService);

  protected readonly attention = rxResource({ stream: () => this.dashboard.attention() });
  protected readonly found = computed(() =>
    (this.attention.value() ?? [])
      .filter((a) => a.count > 0)
      .map((a) => ({ ...a, ...LISTS[a.kind] })),
  );

  /** Counts again: something on the dashboard changed. */
  reload(): void {
    this.attention.reload();
  }
}
