import { Component, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter, RouteReuseStrategy } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { RecordRouteReuseStrategy } from './record-route-reuse';

@Component({ template: '{{ id }}' })
class RecordPage {
  protected readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');
}

describe('RecordRouteReuseStrategy', () => {
  async function open(): Promise<RouterTestingHarness> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'quotes/:id', component: RecordPage }]),
        { provide: RouteReuseStrategy, useClass: RecordRouteReuseStrategy },
      ],
    });
    return RouterTestingHarness.create('/quotes/1');
  }

  it('rebuilds the page for another record', async () => {
    const harness = await open();
    await harness.navigateByUrl('/quotes/2');
    expect(harness.routeNativeElement?.textContent).toBe('2');
  });

  it('keeps the page when only the query changes', async () => {
    const harness = await open();
    const before = harness.routeDebugElement!.componentInstance;
    await harness.navigateByUrl('/quotes/1?tab=2');
    expect(harness.routeDebugElement!.componentInstance).toBe(before);
  });
});
