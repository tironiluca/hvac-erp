import { DataTableColumn } from './data-table.model';
import { StoreOwnedRow, withStoreColumn } from './store-column';

describe('withStoreColumn', () => {
  const columns: DataTableColumn<StoreOwnedRow>[] = [
    { key: 'number', header: 'n' },
    { key: 'client', header: 'c' },
    { key: 'date', header: 'd' },
  ];

  it('leaves the columns as they are for one store in view', () => {
    expect(withStoreColumn(columns, 'client', false)).toBe(columns);
  });

  it('adds a sortable store column after the given one while several stores are mixed', () => {
    const result = withStoreColumn(columns, 'client', true);

    expect(result.map((c) => c.key)).toEqual(['number', 'client', 'store', 'date']);
    const store = result[2];
    expect([store.header, store.sort]).toEqual(['workspace.store', 'store']);
    expect(store.value!({ storeId: 2, storeName: 'Branch' })).toBe('Branch');
  });
});
