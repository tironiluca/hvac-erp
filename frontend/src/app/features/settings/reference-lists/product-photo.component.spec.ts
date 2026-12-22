import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { aProductAdmin } from '../../../testing/api-fixtures';
import { MAX_PHOTO_BYTES, ProductPhotoComponent } from './product-photo.component';

describe('ProductPhotoComponent', () => {
  let links = 0;
  const lists = {
    productPhotoUrl: vi.fn(() => of({ url: `https://storage.example/signed/${++links}` })),
    setProductPhoto: vi.fn(() => of(aProductAdmin({ hasPhoto: true }))),
    removeProductPhoto: vi.fn(() => of(aProductAdmin({ hasPhoto: false }))),
  };
  const error = vi.fn();
  const changed = vi.fn();

  async function render(hasPhoto: boolean) {
    TestBed.configureTestingModule({
      imports: [
        ProductPhotoComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: ReferenceListsService, useValue: lists },
        { provide: SnackbarService, useValue: { error } },
      ],
    });
    const fixture = TestBed.createComponent(ProductPhotoComponent);
    fixture.componentRef.setInput('productId', 7);
    fixture.componentRef.setInput('hasPhoto', hasPhoto);
    fixture.componentInstance.changed.subscribe(changed);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      image: () => element.querySelector('img')?.src,
      buttons: () => [...element.querySelectorAll('button')].map((b) => b.textContent?.trim()),
      settle: async () => {
        fixture.detectChanges();
        await fixture.whenStable();
        fixture.detectChanges();
      },
      choose: (file: File) =>
        (fixture.componentInstance as unknown as { choose(e: unknown): void }).choose({
          target: { files: [file], value: file.name },
        }),
      remove: () => (fixture.componentInstance as unknown as { remove(): void }).remove(),
    };
  }

  const photo = (bytes = 10) =>
    new File([new Uint8Array(bytes)], 'unit.jpg', { type: 'image/jpeg' });

  beforeEach(() => {
    links = 0;
    vi.clearAllMocks();
  });

  it('asks for no link while there is no photo, and shows the one just set', async () => {
    const view = await render(false);
    expect(lists.productPhotoUrl).not.toHaveBeenCalled();
    expect(view.buttons()).toEqual(['referenceLists.photo.add']);

    const file = photo();
    view.choose(file);
    await view.settle();

    expect(lists.setProductPhoto).toHaveBeenCalledWith(7, file);
    expect(view.image()).toBe('https://storage.example/signed/1');
    expect(changed).toHaveBeenCalledOnce();
  });

  it('gets a new link for a replaced photo, and none once it is removed', async () => {
    const view = await render(true);
    expect(view.image()).toBe('https://storage.example/signed/1');

    view.choose(photo());
    await view.settle();
    expect(view.image()).toBe('https://storage.example/signed/2');

    view.remove();
    await view.settle();
    expect(view.image()).toBeUndefined();
    expect(view.buttons()).toEqual(['referenceLists.photo.add']);
    expect(changed).toHaveBeenCalledTimes(2);
  });

  it('keeps the photo it has when a file is too large or refused', async () => {
    const view = await render(true);

    view.choose(photo(MAX_PHOTO_BYTES + 1));
    expect(lists.setProductPhoto).not.toHaveBeenCalled();
    expect(error).toHaveBeenLastCalledWith('referenceLists.photo.tooLarge');

    lists.setProductPhoto.mockReturnValueOnce(throwError(() => new Error('offline')));
    view.choose(photo());
    await view.settle();
    expect(error).toHaveBeenCalledTimes(2);
    expect(view.image()).toBe('https://storage.example/signed/1');
    expect(changed).not.toHaveBeenCalled();
  });
});
