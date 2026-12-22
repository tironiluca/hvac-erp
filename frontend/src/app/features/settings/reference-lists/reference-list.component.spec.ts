import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { LookupsService } from '../../../core/services/lookups.service';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { anInstaller, aProductAdmin } from '../../../testing/api-fixtures';
import { ReferenceListComponent } from './reference-list.component';

describe('ReferenceListComponent', () => {
  const list = vi.fn((key: string) =>
    of({
      items: [key === 'installers' ? anInstaller() : aProductAdmin()],
      total: 1,
      page: 1,
      size: 25,
    }),
  );

  async function open(url: string, stores = ['Centre']) {
    list.mockClear();
    TestBed.configureTestingModule({
      imports: [
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([
          { path: 'products', component: ReferenceListComponent, data: { list: 'products' } },
          { path: 'installers', component: ReferenceListComponent, data: { list: 'installers' } },
          { path: 'operators', component: ReferenceListComponent, data: { list: 'operators' } },
        ]),
        { provide: ReferenceListsService, useValue: { list } },
        {
          provide: LookupsService,
          useValue: { getProductPriceLists: () => of([{ id: 3, description: 'Promo' }]) },
        },
        {
          provide: TenantAdminService,
          useValue: {
            getStores: () => of(stores.map((name, i) => ({ id: i + 1, name, isActive: true }))),
          },
        },
      ],
    });
    const harness = await RouterTestingHarness.create();
    const screen = await harness.navigateByUrl(url, ReferenceListComponent);
    return { harness, screen: screen as unknown as { setFilter(k: string, v: unknown): void } };
  }

  it('asks for the products of the category and price list in the address', async () => {
    const { harness, screen } = await open('/products?category=Indoor&priceListId=3');
    expect(list).toHaveBeenLastCalledWith(
      'products',
      expect.objectContaining({ category: 'Indoor', priceListId: 3, sort: 'brand:asc' }),
    );
    harness.detectChanges();
    // The price list filter shows the list's name, not its id.
    expect(harness.routeNativeElement?.textContent).toContain('Promo');

    screen.setFilter('category', null);
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/products?priceListId=3');
    expect(list.mock.lastCall).not.toContainEqual(expect.objectContaining({ category: 'Indoor' }));
  });

  it('says which store an installer works for once the company has several', async () => {
    const one = await open('/installers');
    one.harness.detectChanges();
    expect(one.harness.routeNativeElement?.textContent).not.toContain('referenceLists.everyStore');

    TestBed.resetTestingModule();
    const { harness } = await open('/installers?storeId=2', ['Centre', 'Airport']);
    harness.detectChanges();
    expect(list).toHaveBeenLastCalledWith('installers', expect.objectContaining({ storeId: 2 }));
    expect(harness.routeNativeElement?.textContent).toContain('referenceLists.everyStore');
    expect(harness.routeNativeElement?.textContent).toContain('Airport');
  });

  it('gives a list without filters of its own only the status one', async () => {
    const { harness } = await open('/operators?category=Indoor');
    expect(list).toHaveBeenLastCalledWith(
      'operators',
      expect.not.objectContaining({ category: 'Indoor' }),
    );
    expect(
      harness.routeNativeElement?.querySelectorAll('mat-form-field[hvacTableFilters]'),
    ).toHaveLength(1);
  });
});
