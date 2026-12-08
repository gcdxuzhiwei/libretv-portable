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

async function sendStatus(req, res) {
  let status = await getStatus(req.headers.cookie ?? '');
  const headers = { 'content-type': 'application/json', 'cache-control': 'no-store' };
  if (!status.verified) {
    const response = await fetch(new URL('/api/auth', upstream), {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ password: process.env.PASSWORD }),
      signal: AbortSignal.timeout(5000),
    });
    const session = response.headers.getSetCookie().find(cookie => cookie.startsWith('ltv_session='));
    await response.body?.cancel();
    if (!response.ok || !session) throw new Error(`Login returned ${response.status}`);
    status = await getStatus(session.split(';', 1)[0]);
    if (!status.verified) throw new Error('LibreTV did not verify the new session');
    headers['set-cookie'] = session;
  }
  res.writeHead(200, headers).end(JSON.stringify(status));
}

function proxy(req, res) {
  const headers = proxyHeaders(req.headers);
  headers['x-forwarded-host'] = req.headers.host;
  headers['x-forwarded-proto'] = 'http';
  headers['x-forwarded-port'] = '8080';
  delete headers['x-forwarded-for'];
  delete headers['x-real-ip'];
  const outgoing = request(upstream, { path: req.url, method: req.method, headers }, incoming => {
    res.writeHead(incoming.statusCode, proxyHeaders(incoming.headers));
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

createServer((req, res) => {
  const { host, origin, 'sec-fetch-site': fetchSite } = req.headers;
  if (!localHosts.has(host) || fetchSite === 'cross-site' || (origin && origin !== `http://${host}`)) {
    sendError(res, 403);
    return;
  }
  if (req.method === 'GET' && req.url.split('?', 1)[0] === '/api/status') {
    sendStatus(req, res).catch(error => {
      console.error(`LibreTV automatic login: ${error.message}`);
      sendError(res, 502);
    });
    return;
  }
  proxy(req, res);
}).listen(8080, '127.0.0.1');
