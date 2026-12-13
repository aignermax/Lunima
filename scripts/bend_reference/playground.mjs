// Independent diagnostic using the linked playground's CPU engine, without a browser.
import { createHash } from 'node:crypto';
import { mkdtemp, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'https://www.kithminrw.com/silicon-photonics-lasers-tutorial/assets/playground/';
const hashes = {
  'pg-core.js': '6a04591da62356afce1581f0df2f1c93b573137b98265282051e76246494ba50',
  'pg-presets.js': 'b052295e8ab9e54096fffd925217d7b9079c755a00881722428978640973f951',
  'pg-materials.js': '81a386e3a3fc36a826d989ea8340032afbdab89863c0effeff5c159db4b24b98',
};
const directory = await mkdtemp(join(tmpdir(), 'lunima-playground-'));
await writeFile(join(directory, 'package.json'), '{"type":"module"}');
for (const [file, expected] of Object.entries(hashes)) {
  const response = await fetch(base + file, { signal: AbortSignal.timeout(20000) });
  if (!response.ok) throw new Error(`Download failed: ${file} ${response.status}`);
  const bytes = Buffer.from(await response.arrayBuffer());
  if (createHash('sha256').update(bytes).digest('hex') !== expected)
    throw new Error(`Upstream changed: ${file}; do not silently replace the reference`);
  await writeFile(join(directory, file), bytes);
}
const { buildGrid, CpuEngine, Analyzer, stepTable, hzEnergy, C_UM_FS } =
  await import(pathToFileURL(join(directory, 'pg-core.js')));
const { makeScene, DEFAULT_SIM } = await import(pathToFileURL(join(directory, 'pg-presets.js')));
const scene = makeScene({ preset: 'bend', p: { R: 2, w: 0.5 },
  core: 2.848, clad: 1.444, mat: '2d', sim: { ...DEFAULT_SIM, engine: 'cpu' } });
const grid = buildGrid(scene);
const engine = new CpuEngine(grid);
const analyzer = new Analyzer(grid);
let steps = 0, maximum = 0, low = 0, energy = 0;
const started = performance.now();
while (low < 3) {
  if (performance.now() - started > 300000) throw new Error('CPU cross-check exceeded 300 seconds');
  const count = 64;
  const table = stepTable(grid, steps, count);
  const result = await engine.run(table.tab, count, table.steps.length);
  analyzer.add(result.rec, table.steps);
  steps += count;
  energy = hzEnergy(grid, engine.fields().hz);
  if (!Number.isFinite(energy) || energy >= 1e30) throw new Error('Unstable fields');
  maximum = Math.max(maximum, energy);
  low = steps * grid.dt > grid.tEnd && energy < scene.run.decay * maximum ? low + 1 : 0;
  if (steps * grid.dt * grid.d / C_UM_FS >= scene.run.maxTime)
    throw new Error('Pulse did not decay before the preset time limit');
}
const spectrum = analyzer.spectra();
const output = spectrum.ports.find(port => port.name === 'out');
const record = {
  source: base, hashes, node: process.version, utc: new Date().toISOString(),
  description: 'R=2 um diagnostic; original preset planes, no equal-length straight normalization',
  scene, grid: { nx: grid.nx, ny: grid.ny, dx_um: grid.d, steps, energy_ratio: energy / maximum },
  samples: [0, 50, 100].map(i => ({ wavelength_nm: spectrum.lam[i] * 1000,
    fundamental_transmission: output.T[0][i], total_transmission: output.Ttot[i],
    input_power: spectrum.Pin[i] })),
};
if (!process.argv[2]) throw new Error('Usage: node playground.mjs output.json');
await writeFile(process.argv[2], JSON.stringify(record, null, 2) + '\n');
console.log(JSON.stringify(record.samples));
