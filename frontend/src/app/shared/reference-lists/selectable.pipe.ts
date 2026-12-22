import { Pipe, PipeTransform } from '@angular/core';
import { ReferenceEntry } from '../../core/models/lookup.model';

/**
 * The entries a picker offers: the active ones, plus any retired one the record already names (so
 * an old quote still shows its operator). Pass the control's value: one id, several, or none. For
 * installers pass the record's store too: those who work only for another one are not offered.
 */
export function selectableEntries<T extends ReferenceEntry & { storeId?: number | null }>(
  entries: readonly T[] | null | undefined,
  selected?: number | readonly number[] | null,
  storeId?: number | null,
): T[] {
  const keep = new Set(Array.isArray(selected) ? selected : selected == null ? [] : [selected]);
  const elsewhere = (entry: T) =>
    storeId != null && entry.storeId != null && entry.storeId !== storeId;
  return (entries ?? []).filter(
    (entry) => keep.has(entry.id) || (entry.active !== false && !elsewhere(entry)),
  );
}

/** `@for (op of operators() | selectable: form.controls.operatorId.value; …)` — see {@link selectableEntries}. */
@Pipe({ name: 'selectable' })
export class SelectablePipe implements PipeTransform {
  transform<T extends ReferenceEntry & { storeId?: number | null }>(
    entries: readonly T[] | null | undefined,
    selected?: number | readonly number[] | null,
    storeId?: number | null,
  ): T[] {
    return selectableEntries(entries, selected, storeId);
  }
}
