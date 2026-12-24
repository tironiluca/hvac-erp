# Importing from a previous system

A new deployment usually starts from another system's clients, catalogue and work still open. Export them as CSV (`;`, `,` or tab separated, UTF-8, header row first) and run, from `backend/src/HvacErp.Api`:

```bash
dotnet run -- import price-lists lists.csv products units.csv clients clients.csv            # dry run
dotnet run -- import price-lists lists.csv products units.csv clients clients.csv --apply    # write
```

[Open quotes and repairs](#open-quotes-and-repairs) follow, once those are in.

| Kind | Matched on | Columns |
| --- | --- | --- |
| `clients` | `code` | `full_name` (required for a new client), `address`, `city`, `phone`, `mobile`, `email`, `tax_code`, `shipping_address`, `shipping_city`, `source` (a client source, created if new), `referred_by` (another client's code, in the file or already stored) |
| `price-lists` | `description` | `vat`, `markup`, `initial_discount`, `transport_fee`, `waste_disposal_fee`, `deposit_fee`, `covers_external_code`, `discount_tiers` (e.g. `10\|5` or `10+5`; replaces the list's tiers) |
| `products` | `price_list` + `brand` + `model` | `price` (required for a new unit), `category` (`Outdoor` / `Indoor`), `accessories`, `cooling_class`, `heating_class`, `cover_code`, `color`, `dimensions`, `ean`, `extra_price`, `filters`, `ref_warranty`, `stock`, `stock_notes`, `location`, `max_btu`, `max_liters`, `power`, `hydronic_price`, `is_hydronic`, `price_not_prepared`, `price_prepared`, `noise_level`, `refrigerant_gas`, `wifi`, `active` |

- **Repeatable.** A row whose key exists updates it, a new key adds one, matched case-insensitively; running the same files again reports every row *unchanged*. An empty cell keeps what is stored: the importer adds and updates, it never erases or deletes.
- **Merged clients stay merged.** A row with the code of a client that was [merged into another](features.md#possible-duplicates) is left alone and noted; quotes, repairs and referrals that name that code go to the client that stayed.
- **All or nothing.** Without `--apply` it only reports what it would add, update and reject, line by line. With `--apply` it writes every file in one transaction, and only when no row in any file is rejected (unknown price list or referral, duplicate key, text longer than the column, a number it cannot read…). Exit code 0 when clean, 1 with rejections, 2 for a usage error.
- **Formats.** Headers ignore case, spaces, `_` and `-` (`Full Name` = `full_name`); unknown columns are listed and ignored. Numbers take either decimal separator (`1234.50`, `1.234,50`, `1,234.50`, `€ 99`); yes/no columns take `true/false`, `yes/no`, `si/no`, `1/0` or `x`.
- **Order matters.** Files run in the order given and see each other's rows, so put `price-lists` before the `products` that name them.
- **Tenant and store.** Rows go to the first tenant unless `--tenant <id>` names another, as for `seed`; quotes and repairs go to its first store unless `--store <id>` names another. The import is not recorded in the audit log (a command-line run has no signed-in user); keep its report.

## Open quotes and repairs

Import these once, on the day you switch, when the clients and the catalogue are in:

```bash
dotnet run -- import statuses statuses.csv quotes quotes.csv quote-lines quote-lines.csv repairs repairs.csv repair-lines repair-lines.csv
```

| Kind | Matched on | Columns |
| --- | --- | --- |
| `statuses` | `kind` + `from` | `kind` (`quote` or `repair`), `from` (the old system's wording or number), `to` (a status here, by code or label). Not stored: it translates the files after it |
| `quotes` | `number` + `version` + `revision`, per store | `number` (`12`, `12/2` or `12/2.1`), `version`, `revision` (when they are columns of their own), `client` (a code), `date` and `final_price` (all three required for a new quote), `status`, `status_date`, `department`, `vat` (codes or labels), `machines_price`, `installation_price`, `manual_discount`, `predisposed`, `installation_address`, `installation_city`, `installation_position_notes` |
| `quote-lines` | the quote + the item | the quote's `number` (`version`, `revision`); then one of: `price_list`, `brand` and `model` (a unit), `service_item` (code or name), `extra` (code or label); `quantity`, `unit_price` |
| `repairs` | `client` + `date` + `description`, per store | `type` (`Repair` or `Revision`), `status`, `status_date`, `brand`, `urgent`, `predisposed`, `all_inclusive`, `unit_count`, `split_count`, `rounding`, `installation_date` |
| `repair-lines` | the repair + the item | the repair's `client`, `date` and `description`; `service_item`, `quantity`, `unit_price` |

The rules above hold here too. In addition:

- **Prices are the ones in the files.** A quote keeps the `final_price` the customer was told until somebody saves it in the app, which prices its lines from today's catalogue. A line without `unit_price` takes the catalogue's; without `quantity`, one.
- **Statuses.** Without a status a quote is a draft and a repair is new. A status the importer does not recognise rejects its row, naming the ones it knows: add it to the statuses file. Each status is recorded in the history on `status_date`, or else on the record's own date.
- **Numbers go on.** The next new quote takes the number after the highest one imported. A number belongs to one client; its versions and revisions hang from the first.
- **Confirmed quotes** can be scheduled for installation. The import queues no ERP order for them; *Send to ERP* on the quote does.
- **Days** are read as `2026-05-31` or `31/05/2026`, day first; a time after the day is ignored.
- **A later run** puts back what the files say, except on a quote confirmed here or a repair closed here: those are left as they are, with a note in the report.
