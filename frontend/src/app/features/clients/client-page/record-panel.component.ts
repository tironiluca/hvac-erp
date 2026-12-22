import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  contentChild,
  Directive,
  inject,
  input,
  signal,
  TemplateRef,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoModule } from '@jsverse/transloco';

/** How many records a panel shows before "Show all". */
export const PANEL_PREVIEW = 5;

/**
 * The records of a panel and how each is drawn:
 * `<ng-template [hvacRecordRow]="quotes" let-quote>…</ng-template>`.
 */
@Directive({ selector: 'ng-template[hvacRecordRow]' })
export class RecordRowDirective<T> {
  readonly records = input.required<readonly T[]>({ alias: 'hvacRecordRow' });
  readonly template = inject<TemplateRef<{ $implicit: T }>>(TemplateRef);

  /** Types `let-quote` as a record of the list. */
  static ngTemplateContextGuard<T>(
    _: RecordRowDirective<T>,
    context: unknown,
  ): context is { $implicit: T } {
    return true;
  }
}

/**
 * One kind of record on the client page: a card with how many there are, the first few of them and
 * the rest behind "Show all". The API sends the newest ones only, and the panel says so.
 */
@Component({
  selector: 'hvac-record-panel',
  imports: [NgTemplateOutlet, MatButtonModule, TranslocoModule],
  template: `
    <section class="hvac-card record-panel" [attr.aria-label]="title() | transloco">
      <h2 class="hvac-card__title">
        {{ title() | transloco }} <span class="record-panel__count">{{ total() }}</span>
      </h2>
      @if (row().records().length === 0) {
        <p class="record-panel__note">{{ empty() | transloco }}</p>
      } @else {
        <ul class="record-panel__list">
          @for (record of shown(); track $index) {
            <li>
              <ng-container *ngTemplateOutlet="row().template; context: { $implicit: record }" />
            </li>
          }
        </ul>
        @if (expandable()) {
          <button
            mat-button
            type="button"
            [attr.aria-expanded]="expanded()"
            (click)="expanded.set(!expanded())"
          >
            {{
              (expanded() ? 'clients.page.showLess' : 'clients.page.showAll')
                | transloco: { count: row().records().length }
            }}
          </button>
        }
        @if (total() > row().records().length && (expanded() || !expandable())) {
          <p class="record-panel__note">
            {{
              'clients.page.newestOnly'
                | transloco: { count: row().records().length, total: total() }
            }}
          </p>
        }
      }
    </section>
  `,
  styleUrl: './record-panel.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecordPanelComponent {
  /** Translation keys of the heading and of what an empty panel says. */
  readonly title = input.required<string>();
  readonly empty = input.required<string>();
  /** How many records there are, sent or not. */
  readonly total = input.required<number>();

  protected readonly row = contentChild.required<RecordRowDirective<unknown>>(RecordRowDirective);
  protected readonly expanded = signal(false);
  protected readonly expandable = computed(() => this.row().records().length > PANEL_PREVIEW);
  protected readonly shown = computed(() =>
    this.expanded() ? this.row().records() : this.row().records().slice(0, PANEL_PREVIEW),
  );
}
