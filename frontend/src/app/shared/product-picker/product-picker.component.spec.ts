import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { Product } from '../../core/models/lookup.model';
import { LookupsService } from '../../core/services/lookups.service';
import { PICKER_PAGE, ProductPickerComponent, productLabel } from './product-picker.component';
import { aProduct } from '../../testing/api-fixtures';

const unit = (id: number, model: string) => aProduct({ id, model, price: 100, maxBtu: 9000 });

@Component({
  imports: [ReactiveFormsModule, ProductPickerComponent],
  template: `<hvac-product-picker
    [formControl]="control"
    category="Indoor"
    label="Unit"
    [known]="known()"
    [within]="within()"
    (picked)="picked.push($event)"
  />`,
})
class HostComponent {
  control = new FormControl<number | null>(null, Validators.required);
  known = signal<ReadonlyMap<number, Product>>(new Map());
  within = signal<ReadonlySet<number> | null>(null);
  picked: Product[] = [];
}

describe('ProductPickerComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let getProducts: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    getProducts = vi.fn(() =>
      of(Array.from({ length: PICKER_PAGE + 1 }, (_, i) => unit(i + 1, `M${i + 1}`))),
    );
    TestBed.configureTestingModule({
      imports: [
        HostComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [{ provide: LookupsService, useValue: { getProducts } }],
    });
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
  });

  afterEach(() => vi.useRealTimers());

  const input = () => fixture.nativeElement.querySelector('input') as HTMLInputElement;
  const picker = () => fixture.debugElement.children[0].componentInstance as ProductPickerComponent;

  it('searches only among the units that fit, and not at all when none does', () => {
    const { within } = fixture.componentInstance;
    within.set(new Set([7, 3]));
    fixture.detectChanges();
    vi.advanceTimersByTime(250);
    expect(getProducts.mock.calls).toEqual([
      [{ category: 'Indoor', search: '', limit: PICKER_PAGE + 1, within: [3, 7] }],
    ]);

    within.set(new Set([3, 7]));
    fixture.detectChanges();
    expect(getProducts).toHaveBeenCalledTimes(1);

    within.set(new Set());
    fixture.detectChanges();
    expect(getProducts).toHaveBeenCalledTimes(1);
    expect(picker()['options']()).toEqual([]);
    expect(picker()['nothingFits']()).toBe(true);
  });

  it('asks the server for one page more than it shows, in its category', () => {
    vi.advanceTimersByTime(250);
    expect(getProducts).toHaveBeenCalledWith({
      category: 'Indoor',
      search: '',
      limit: PICKER_PAGE + 1,
    });
    expect(picker()['options']().length).toBe(PICKER_PAGE);
    expect(picker()['hasMore']()).toBe(true);

    input().value = 'ftxm 25';
    input().dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(250);
    expect(getProducts).toHaveBeenLastCalledWith({
      category: 'Indoor',
      search: 'ftxm 25',
      limit: PICKER_PAGE + 1,
    });
  });

  it('sets the id and hands over the unit when one is picked', () => {
    const chosen = unit(7, 'FTXM25A');
    picker()['select']({ option: { value: chosen } } as never);

    expect(fixture.componentInstance.control.value).toBe(7);
    expect(fixture.componentInstance.picked).toEqual([chosen]);
  });

  it("shows a saved unit's label once the form knows the unit", async () => {
    fixture.componentInstance.control.setValue(3);
    fixture.detectChanges();
    expect(input().value).toBe('');

    const saved = unit(3, 'FTXA25B');
    fixture.componentInstance.known.set(new Map([[3, saved]]));
    fixture.detectChanges();
    await Promise.resolve(); // the autocomplete writes the box a microtask later
    expect(input().value).toBe(productLabel(saved));
    expect(productLabel(saved)).toBe('Daikin FTXA25B — R32 — 9000 BTU');
  });
});
