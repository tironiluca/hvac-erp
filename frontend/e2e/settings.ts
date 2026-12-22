/** Where the pieces of an end-to-end run listen, and who signs in. Ports of their own, so a run never meets a development server. */
export const SPA_URL = 'http://localhost:4300';
export const API_URL = 'http://localhost:5399';
export const SUPABASE_URL = 'http://localhost:5400';

/** The first administrator of the test database (`Bootstrap:AdminEmail`), known to `supabase-stub.mjs`. */
export const ADMIN = { email: 'admin@e2e.example.com', password: 'e2e-password' };
