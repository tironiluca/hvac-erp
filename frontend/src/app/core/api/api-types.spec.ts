import type { ApiQuery, ApiSchemas, Narrow } from './api-types';

// The compiler does the checking: an expected error that no longer occurs fails the build of the specs.
describe('API types', () => {
  it('narrow a property to values the API can send, and to nothing else', () => {
    type Row = Narrow<ApiSchemas['RepairListItemDto'], { status: 'New' | 'Closed' }>;
    const status: Row['status'] = 'New';

    // @ts-expect-error `state` is not a property of the row: a rename in the API must not pass.
    type Renamed = Narrow<ApiSchemas['RepairListItemDto'], { state: 'New' }>;
    // @ts-expect-error `status` is text in the API.
    type Retyped = Narrow<ApiSchemas['RepairListItemDto'], { status: number }>;
    // @ts-expect-error a client's city may be null, and who reads it has to say what then.
    const city: string = null as ApiSchemas['ClientDto']['city'];
    const unused: Partial<Renamed & Retyped> = {};

    expect([status, city, unused]).toEqual(['New', null, {}]);
  });

  it('describe the query parameters of a list', () => {
    const query: ApiQuery<'/api/clients'> = { page: 2, sort: 'city:desc' };
    // @ts-expect-error not a filter of the client list.
    query.town = 'Bergamo';

    expect(query.page).toBe(2);
  });
});
