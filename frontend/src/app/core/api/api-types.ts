import type { components, paths } from './schema';

/**
 * The API's request and response types by their C# name, from its OpenAPI document. `schema.ts` is
 * generated: change the C# type, then see "API types" in docs/development.md.
 */
export type ApiSchemas = components['schemas'];

/** The query parameters of a `GET`, by the endpoint's path. */
export type ApiQuery<P extends keyof paths> = paths[P] extends {
  get: { parameters: { query?: infer Q } };
}
  ? NonNullable<Q>
  : never;

/**
 * `T` with some properties told apart more finely than the document can: a lookup code that the SPA
 * knows as a union of literals, a drawing the API stores without reading it. Naming a property `T`
 * does not have, or a type the API could not send there, does not compile.
 */
export type Narrow<T, R extends { [K in keyof R]: K extends keyof T ? T[K] : never }> = Omit<
  T,
  keyof R
> &
  R;
