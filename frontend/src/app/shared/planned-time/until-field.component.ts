import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  input,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { merge } from 'rxjs';
import { DaySlot } from '../../core/models/installation.model';
import { toLocalDateIso } from '../../core/utils/date.util';
import { endOf, MAX_HALF_DAYS, PlannedDay, startingSlot } from './planned-time';

/**
 * Until when an appointment lasts, chosen as the day it ends rather than as a number of half-days, which is what
 * the form keeps. Null: it is over with the time band it starts in.
 */
@Component({
  selector: 'hvac-until-field',
  imports: [DatePipe, ReactiveFormsModule, MatFormFieldModule, MatSelectModule, TranslocoModule],
  template: `
    <mat-form-field appearance="outline">
      <mat-label>{{ 'installations.until' | transloco }}</mat-label>
      <mat-select [formControl]="halfDays()" canSelectNullableOptions>
        <mat-option [value]="null">{{ 'installations.sameDay' | transloco }}</mat-option>
        @for (option of options(); track option.halfDays) {
          <mat-option [value]="option.halfDays">
            {{ option.end.day | date: 'EEE d MMM' }}
            @if (option.end.slot === 'Morning') {
              · {{ 'installations.slots.Morning' | transloco }}
            }
          </mat-option>
        }
      </mat-select>
    </mat-form-field>
  `,
  styles: `
    :host {
      display: block;
    }

    mat-form-field {
      width: 100%;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UntilFieldComponent implements OnInit {
  private destroyRef = inject(DestroyRef);

  readonly date = input.required<FormControl<Date | null>>();
  readonly slot = input.required<FormControl<DaySlot>>();
  readonly halfDays = input.required<FormControl<number | null>>();

  protected readonly options = signal<{ halfDays: number; end: PlannedDay }[]>([]);

  ngOnInit(): void {
    let before = this.slot().value;
    this.slot()
      .valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((slot) => {
        this.keepEnd(before, slot);
        before = slot;
      });
    // Work that goes on after a morning takes the afternoon too.
    this.halfDays()
      .valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((length) => {
        const slot = startingSlot(this.slot().value, length);
        if (slot !== this.slot().value) this.slot().setValue(slot);
      });
    merge(this.date().valueChanges, this.slot().valueChanges)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.offer());
    this.offer();
  }

  /** Starting half a day later or earlier keeps the day it ends; choosing a morning is only that morning. */
  private keepEnd(before: DaySlot, slot: DaySlot): void {
    const length = this.halfDays().value;
    if (length === null || slot === before) return;
    const kept =
      slot === 'Afternoon' && before === 'FullDay'
        ? length - 1
        : slot === 'FullDay' && before === 'Afternoon'
          ? Math.min(length + 1, MAX_HALF_DAYS)
          : slot === 'FullDay'
            ? length
            : null;
    if (kept !== length) this.halfDays().setValue(kept);
  }

  private offer(): void {
    const date = this.date().value;
    const slot = this.slot().value;
    if (!date || !['Morning', 'Afternoon', 'FullDay'].includes(slot)) {
      this.options.set([]);
      return;
    }
    const first = slot === 'Afternoon' ? 2 : 3;
    this.options.set(
      Array.from({ length: MAX_HALF_DAYS - first + 1 }, (_, i) => first + i).map((halfDays) => ({
        halfDays,
        end: endOf({ date: toLocalDateIso(date), slot, halfDays })!,
      })),
    );
  }
}
