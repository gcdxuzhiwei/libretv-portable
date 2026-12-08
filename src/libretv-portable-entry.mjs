import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { createServer } from 'node:net';

// Closing the launcher closes this pipe, even if Windows terminates the launcher unexpectedly.
process.stdin.once('end', () => process.exit(0));
process.stdin.once('error', () => process.exit(1));
process.stdin.resume();

// The internal Next.js listener uses a free loopback port. The browser-facing URL stays fixed.
const probe = createServer();
await new Promise((resolve, reject) => {
  probe.once('error', reject);
  probe.listen(0, '127.0.0.1', resolve);
});
const { port } = probe.address();
await new Promise((resolve, reject) => probe.close(error => error ? reject(error) : resolve()));

process.env.HOSTNAME = '127.0.0.1';
process.env.PORT = String(port);
process.env.LIBRETV_UPSTREAM_PORT = String(port);
process.env.NODE_ENV = 'production';
process.env.NEXT_TELEMETRY_DISABLED = '1';
process.env.DEFAULT_IMAGE_MODE = 'proxy';
process.env.DEFAULT_SOURCES = readFileSync(new URL('./sources.json', import.meta.url), 'utf8');

createRequire(import.meta.url)('./app/server.js');
await import('./local-login.mjs');
