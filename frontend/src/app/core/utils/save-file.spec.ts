import { vi } from 'vitest';
import { safeFileName, saveFile } from './save-file';

describe('saveFile', () => {
  const originalCreate = URL.createObjectURL;
  const originalRevoke = URL.revokeObjectURL;

  afterEach(() => {
    URL.createObjectURL = originalCreate;
    URL.revokeObjectURL = originalRevoke;
    vi.useRealTimers();
  });

  it('clicks a temporary download link to the blob, then releases it', () => {
    vi.useFakeTimers();
    URL.createObjectURL = vi.fn(() => 'blob:test/1');
    URL.revokeObjectURL = vi.fn();
    const clicked: HTMLAnchorElement[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      clicked.push(this);
    });

    const blob = new Blob(['{}'], { type: 'application/json' });
    saveFile(blob, 'client-C1-data.json');

    expect(URL.createObjectURL).toHaveBeenCalledWith(blob);
    expect(clicked).toHaveLength(1);
    expect(clicked[0].download).toBe('client-C1-data.json');
    expect(clicked[0].href).toBe('blob:test/1');
    expect(clicked[0].isConnected).toBe(false);
    expect(URL.revokeObjectURL).not.toHaveBeenCalled();

    vi.runAllTimers();
    expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:test/1');
    click.mockRestore();
  });
});

describe('safeFileName', () => {
  it('keeps letters, digits and separators and replaces the rest', () => {
    expect(safeFileName('client-C/01 è-data.json')).toBe('client-C-01-è-data.json');
    expect(safeFileName('///')).toBe('file');
  });
});
