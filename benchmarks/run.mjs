// Load test for a running instance. Usage: node benchmarks/run.mjs [baseUrl]
// Needs only Node.js. Client and server share the machine, so results are conservative.
import http from 'node:http';

const base = new URL(process.argv[2] ?? 'http://localhost:8080');
const CONCURRENCY = 32, SECONDS = 5, ROUNDS = 3, REFRESHES = 10;
const agent = new http.Agent({ keepAlive: true, maxSockets: CONCURRENCY });

const post = (path, body = '') => new Promise((resolve, reject) => {
  const start = performance.now();
  const req = http.request({ host: base.hostname, port: base.port, path, method: 'POST', agent,
    headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body) } }, res => {
    res.resume();
    res.on('end', () => resolve({ status: res.statusCode, ms: performance.now() - start }));
  });
  req.on('error', reject);
  req.end(body);
});
const pct = (xs, p) => [...xs].sort((a, b) => a - b)[Math.min(xs.length - 1, Math.floor(xs.length * p))];
const batch = n => JSON.stringify(Array.from({ length: n }, (_, i) => ({
  fromCurrency: ['USD', 'EUR', 'BRL', 'GBP'][i % 4], toCurrency: ['EUR', 'JPY', 'USD', 'CHF'][i % 4], amount: 100 + i })));
const expect = (r, status) => { if (r.status !== status) throw new Error(`HTTP ${r.status}, expected ${status}`); return r.ms; };

async function load(size) {
  const body = batch(size), times = [], start = performance.now(), end = start + SECONDS * 1000;
  await Promise.all(Array.from({ length: CONCURRENCY }, async () => {
    while (performance.now() < end) times.push(expect(await post('/api/currencyconverter/convert', body), 200));
  }));
  return { rps: times.length / ((performance.now() - start) / 1000), p50: pct(times, .5), p95: pct(times, .95), p99: pct(times, .99) };
}

const refresh = [];
for (let i = 0; i < REFRESHES; i++) refresh.push(expect(await post('/api/currencyconverter/update-rates'), 204));
const single = [];
for (let i = 0; i < 500; i++) await post('/api/currencyconverter/convert', batch(1)); // warm-up
for (let i = 0; i < 1000; i++) single.push(expect(await post('/api/currencyconverter/convert', batch(1)), 200));
console.log(`ECB refresh, sequential x${REFRESHES}: p50 ${pct(refresh, .5).toFixed(1)} ms, max ${Math.max(...refresh).toFixed(1)} ms`);
console.log(`Cached conversion, sequential x1000: p50 ${pct(single, .5).toFixed(2)} ms, p95 ${pct(single, .95).toFixed(2)} ms`);
for (const size of [1, 100]) for (let r = 1; r <= ROUNDS; r++) {
  const x = await load(size);
  console.log(`batch=${size} round ${r}: ${x.rps.toFixed(0)} req/s, ${(x.rps * size).toFixed(0)} conversions/s, p50 ${x.p50.toFixed(2)} p95 ${x.p95.toFixed(2)} p99 ${x.p99.toFixed(2)} ms`);
}
agent.destroy();
