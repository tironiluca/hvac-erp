// What the end-to-end suite needs of Supabase, in memory: password sign-in with tokens the API can
// verify (discovery document, ES256 keys) and Storage for generated documents. The database is a real
// Postgres and the API is the real one. For tests only: it knows one user and checks no permissions.
//
// Usage: node supabase-stub.mjs <port> <email> <password> [<key.pem> <certificate.pem>]
// With a key and a certificate it speaks HTTPS, for an API that accepts nothing else (the release-upgrade test).

import { readFileSync } from 'node:fs';
import * as http from 'node:http';
import * as https from 'node:https';
import { generateKeyPairSync, randomUUID, sign } from 'node:crypto';

const [port, email, password, key, cert] = process.argv.slice(2);
const issuer = `${key ? 'https' : 'http'}://localhost:${port}/auth/v1`;

const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' });
const kid = 'e2e';
const jwk = { ...publicKey.export({ format: 'jwk' }), kid, alg: 'ES256', use: 'sig' };

// Always the same id: the API's own user row, made on the first sign-in, outlives a run.
const user = {
  id: '00000000-0000-4000-8000-0000000000e2',
  aud: 'authenticated',
  role: 'authenticated',
  email,
  app_metadata: {},
  user_metadata: {},
  factors: [],
  created_at: '2026-01-01T00:00:00Z',
};

function session() {
  const now = Math.floor(Date.now() / 1000);
  const encode = (value) => Buffer.from(JSON.stringify(value)).toString('base64url');
  const claims = {
    iss: issuer,
    sub: user.id,
    aud: user.aud,
    role: user.role,
    email,
    aal: 'aal1',
    iat: now,
    exp: now + 3600,
  };
  const unsigned = `${encode({ alg: 'ES256', typ: 'JWT', kid })}.${encode(claims)}`;
  const signature = sign('sha256', Buffer.from(unsigned), {
    key: privateKey,
    dsaEncoding: 'ieee-p1363',
  });
  return {
    access_token: `${unsigned}.${signature.toString('base64url')}`,
    token_type: 'bearer',
    expires_in: 3600,
    expires_at: now + 3600,
    refresh_token: randomUUID(),
    user,
  };
}

/** Stored objects by `<bucket>/<path>`. */
const objects = new Map();
/** Signed links: token → object key. */
const links = new Map();

const routes = [
  [
    'GET',
    /^\/auth\/v1\/\.well-known\/openid-configuration$/,
    () => json({ issuer, jwks_uri: `${issuer}/.well-known/jwks.json` }),
  ],
  ['GET', /^\/auth\/v1\/\.well-known\/jwks\.json$/, () => json({ keys: [jwk] })],
  [
    'POST',
    /^\/auth\/v1\/token$/,
    (_, { body, query }) => {
      if (query.get('grant_type') === 'refresh_token') return json(session());
      const given = JSON.parse(body.toString());
      return given.email === email && given.password === password
        ? json(session())
        : json(
            { code: 400, error_code: 'invalid_credentials', msg: 'Invalid login credentials' },
            400,
          );
    },
  ],
  ['GET', /^\/auth\/v1\/user$/, () => json(user)],
  ['POST', /^\/auth\/v1\/logout$/, () => ({ status: 204 })],

  ['GET', /^\/storage\/v1\/bucket\/(.+)$/, ([, name]) => json({ id: name, name })],
  [
    'POST',
    /^\/storage\/v1\/object\/sign\/(.+)$/,
    ([, key]) => {
      if (!objects.has(key)) return json({ error: 'not_found', message: 'Object not found' }, 404);
      const token = randomUUID();
      links.set(token, key);
      return json({ signedURL: `/object/sign/${key}?token=${token}` });
    },
  ],
  [
    'GET',
    /^\/storage\/v1\/object\/sign\/(.+)$/,
    ([, key], { query }) =>
      links.get(query.get('token')) === key ? file(key) : json({ error: 'InvalidJWT' }, 400),
  ],
  [
    'POST',
    /^\/storage\/v1\/object\/(.+)$/,
    ([, key], { body, headers }) => {
      objects.set(key, { body, type: headers['content-type'] ?? 'application/octet-stream' });
      return json({ Key: key });
    },
  ],
  ['GET', /^\/storage\/v1\/object\/(.+)$/, ([, key]) => file(key)],
  [
    'DELETE',
    /^\/storage\/v1\/object\/(.+)$/,
    ([, key]) => json({}, objects.delete(key) ? 200 : 404),
  ],
];

const json = (value, status = 200) => ({
  status,
  type: 'application/json',
  body: JSON.stringify(value),
});
const file = (key) => {
  const stored = objects.get(key);
  return stored ? { status: 200, ...stored } : json({ error: 'not_found' }, 404);
};

async function answerRequest(request, response) {
  // Browsers call the auth endpoints from the SPA's origin.
  response.setHeader('access-control-allow-origin', '*');
  response.setHeader(
    'access-control-allow-headers',
    request.headers['access-control-request-headers'] ?? '*',
  );
  response.setHeader('access-control-allow-methods', 'GET, POST, PUT, DELETE');
  if (request.method === 'OPTIONS') return response.writeHead(204).end();

  const chunks = [];
  for await (const chunk of request) chunks.push(chunk);
  const url = new URL(request.url, `http://localhost:${port}`);
  const path = decodeURIComponent(url.pathname);

  for (const [method, pattern, answer] of routes) {
    const match = request.method === method && pattern.exec(path);
    if (!match) continue;
    const { status, type, body } = answer(match, {
      body: Buffer.concat(chunks),
      query: url.searchParams,
      headers: request.headers,
    });
    return response.writeHead(status, type ? { 'content-type': type } : {}).end(body);
  }
  // Said aloud: a call the stub does not know is a gap in it, not in the product.
  console.error(`supabase-stub: no answer for ${request.method} ${path}`);
  response.writeHead(404, { 'content-type': 'application/json' }).end('{}');
}

const server = key
  ? https.createServer({ key: readFileSync(key), cert: readFileSync(cert) }, answerRequest)
  : http.createServer(answerRequest);
server.listen(Number(port), () => console.log(`supabase-stub: ${issuer}`));
