import { DataTableColumn } from './data-table.model';

/** A list row that belongs to one store. */
export interface StoreOwnedRow {
  storeId: number;
  storeName: string;
}

/** The store column of a list of store-owned rows; sorted by the store's name on the server. */
export function storeColumn<T extends StoreOwnedRow>(): DataTableColumn<T> {
  return { key: 'store', header: 'workspace.store', sort: 'store', value: (row) => row.storeName };
}

/**
 * The columns with the store column after `afterKey` when the user sees several stores at once
 * (`CurrentUserService.listStores`), else the columns as they are.
 */
export function withStoreColumn<T extends StoreOwnedRow>(
  columns: readonly DataTableColumn<T>[],
  afterKey: string,
  severalStores: boolean,
): readonly DataTableColumn<T>[] {
  if (!severalStores) {
    return columns;
  }
  const at = columns.findIndex((column) => column.key === afterKey) + 1;
  return [...columns.slice(0, at), storeColumn<T>(), ...columns.slice(at)];
}
