import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { Attention } from '../../models/dashboard.model';
import { DashboardService } from '../../services/dashboard.service';
import { AttentionPanelComponent } from './attention-panel.component';

describe('AttentionPanelComponent', () => {
  async function show(answer: Observable<Attention[]>) {
    TestBed.configureTestingModule({
      imports: [AttentionPanelComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [
        provideRouter([]),
        { provide: DashboardService, useValue: { attention: () => answer } },
      ],
    });
    const fixture = TestBed.createComponent(AttentionPanelComponent);
    fixture.detectChanges();
    if (answer !== NEVER) await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('links each kind there is something of to its list', async () => {
    const el = await show(
      of([
        { kind: 'IdleQuotes', count: 3 },
        { kind: 'OverdueFollowUps', count: 0 },
        { kind: 'LateInstallations', count: 2 },
        { kind: 'LateVisits', count: 1 },
        { kind: 'StalledExports', count: 4 },
      ]),
    );

    expect(
      [...el.querySelectorAll('a')].map((a) => [
        a.querySelector('span')!.textContent,
        a.getAttribute('href'),
      ]),
    ).toEqual([
      ['3', '/quotes?attention=IdleQuotes'],
      ['2', '/installations/list?attention=LateInstallations'],
      ['1', '/repairs?attention=LateVisits'],
      ['4', '/settings/company/erp-exports?show=Stalled'],
    ]);
  });

  it('says so when there is nothing, while it loads, and when it cannot', async () => {
    expect((await show(of([{ kind: 'IdleQuotes', count: 0 }]))).textContent).toContain(
      'attention.nothing',
    );
    TestBed.resetTestingModule();
    expect((await show(NEVER)).querySelector('mat-spinner')?.getAttribute('aria-label')).toContain(
      'common.loading',
    );
    TestBed.resetTestingModule();
    expect(
      (await show(throwError(() => new Error('down')))).querySelector('[role=alert]')?.textContent,
    ).toContain('attention.loadError');
  });
});
