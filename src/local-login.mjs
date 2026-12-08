import { createServer, request } from 'node:http';

const upstream = new URL(`http://127.0.0.1:${process.env.LIBRETV_UPSTREAM_PORT}`);
const localHosts = new Set(['127.0.0.1:8080', 'localhost:8080']);
const hopByHop = [
  'connection', 'keep-alive', 'proxy-authenticate', 'proxy-authorization',
  'te', 'trailer', 'transfer-encoding', 'upgrade',
];

function proxyHeaders(headers) {
  const result = { ...headers };
  const connectionHeaders = (headers.connection ?? '').toLowerCase().split(',');
  for (const name of [...hopByHop, ...connectionHeaders]) delete result[name.trim()];
  return result;
}

function sendError(res, status) {
  if (res.headersSent) {
    res.destroy();
    return;
  }
  res.writeHead(status, { 'cache-control': 'no-store' }).end();
}

async function getStatus(cookie) {
  const response = await fetch(new URL('/api/status', upstream), {
    headers: { cookie },
    signal: AbortSignal.timeout(5000),
  });
  if (!response.ok) throw new Error(`Status returned ${response.status}`);
  return response.json();
}

async function ensureSession(cookie) {
  const status = await getStatus(cookie);
  if (status.verified) return { status, cookie };

  const response = await fetch(new URL('/api/auth', upstream), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ password: process.env.PASSWORD }),
    signal: AbortSignal.timeout(5000),
  });
  const setCookie = response.headers.getSetCookie().find(value => value.startsWith('ltv_session='));
  await response.body?.cancel();
  if (!response.ok || !setCookie) throw new Error(`Login returned ${response.status}`);
  const cookies = cookie.split(';').map(value => value.trim())
    .filter(value => value && !value.startsWith('ltv_session='));
  cookies.push(setCookie.split(';', 1)[0]);
  const authenticatedCookie = cookies.join('; ');
  const verifiedStatus = await getStatus(authenticatedCookie);
  if (!verifiedStatus.verified) throw new Error('LibreTV did not verify the new session');
  return { status: verifiedStatus, cookie: authenticatedCookie, setCookie };
}

function sendStatus(res, { status, setCookie }) {
  const headers = { 'content-type': 'application/json', 'cache-control': 'no-store' };
  if (setCookie) headers['set-cookie'] = setCookie;
  res.writeHead(200, headers).end(JSON.stringify(status));
}

function proxy(req, res, session) {
  const headers = proxyHeaders(req.headers);
  if (session?.setCookie) headers.cookie = session.cookie;
  headers['x-forwarded-host'] = req.headers.host;
  headers['x-forwarded-proto'] = 'http';
  headers['x-forwarded-port'] = '8080';
  delete headers['x-forwarded-for'];
  delete headers['x-real-ip'];
  const outgoing = request(upstream, { path: req.url, method: req.method, headers }, incoming => {
    const forwarded = proxyHeaders(incoming.headers);
    if (session?.setCookie) {
      forwarded['set-cookie'] = [...(forwarded['set-cookie'] ?? []), session.setCookie];
      forwarded['cache-control'] = 'no-store';
    }
    res.writeHead(incoming.statusCode, forwarded);
    incoming.on('error', () => res.destroy());
    incoming.pipe(res);
  });
  outgoing.on('error', () => sendError(res, 502));
  req.on('error', () => outgoing.destroy());
  res.on('close', () => {
    if (!res.writableFinished) outgoing.destroy();
  });
  req.pipe(outgoing);
}

createServer(async (req, res) => {
  const { host, origin, 'sec-fetch-site': fetchSite } = req.headers;
  if (!localHosts.has(host) || fetchSite === 'cross-site' || (origin && origin !== `http://${host}`)) {
    sendError(res, 403);
    return;
  }
  const path = req.url.split('?', 1)[0];
  const isStatus = req.method === 'GET' && path === '/api/status';
  // The browser needs its cookie before page scripts can issue protected API requests.
  const isDocument = req.method === 'GET' && !path.startsWith('/api/')
    && (req.headers['sec-fetch-mode'] === 'navigate' || req.headers.accept?.includes('text/html'));
  try {
    const session = isStatus || isDocument ? await ensureSession(req.headers.cookie ?? '') : undefined;
    if (res.destroyed) return;
    if (isStatus) sendStatus(res, session);
    else proxy(req, res, session);
  } catch (error) {
    console.error(`LibreTV automatic login: ${error.message}`);
    if (!res.destroyed) sendError(res, 502);
  }
}).listen(8080, '127.0.0.1');
