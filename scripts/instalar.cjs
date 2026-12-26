#!/usr/bin/env node
// npm run instalar: actualiza el proyecto, trae el instalador que GitHub generó y probó
// para esta versión exacta, comprueba su huella y lo abre listo para pulsar «Instalar».
'use strict';

const { spawn, spawnSync } = require('child_process');
const crypto = require('crypto');
const fs = require('fs');
const os = require('os');
const path = require('path');

const root = path.resolve(__dirname, '..');
const repo = 'jeffer91/configmipc';
const args = process.argv.slice(2);
const option = name => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : null; };
const local = option('--archivo'); // solo para la prueba automática
const silent = args.includes('--silencioso');

const say = text => console.log('[ConfigMiPC] ' + text);
const fail = text => { console.error('\n[ConfigMiPC] ' + text); process.exit(1); };
const wait = ms => new Promise(done => setTimeout(done, ms));
const git = (...a) => spawnSync('git', a, { cwd: root, encoding: 'utf8', windowsHide: true });

function update() {
  if (git('rev-parse', '--abbrev-ref', 'HEAD').stdout.trim() !== 'main') return say('No estás en main: instalo la versión de tu carpeta.');
  if (git('status', '--porcelain', '--untracked-files=no').stdout.trim()) return say('Tienes cambios sin guardar en el proyecto: no lo actualizo.');
  say('Actualizando el proyecto…');
  const pull = git('pull', '--ff-only');
  if (pull.status !== 0) say('No se pudo actualizar; sigo con la versión que tienes.\n' + (pull.stderr || '').trim());
}
async function get(url, accept) {
  const response = await fetch(url, { headers: { 'User-Agent': 'ConfigMiPC', Accept: accept || 'application/vnd.github+json' } });
  return response;
}
async function release(commit) {
  const started = Date.now();
  for (let told = false; ; ) {
    const response = await get(`https://api.github.com/repos/${repo}/releases/tags/build-${commit}`);
    if (response.ok) return response.json();
    if (response.status !== 404) fail(`GitHub respondió ${response.status}. Inténtalo de nuevo en unos minutos.`);
    if (Date.now() - started > 20 * 60000)
      fail('GitHub todavía no tiene listo el instalador de esta versión. Míralo en https://github.com/' + repo + '/actions');
    if (!told) { say('GitHub está generando y probando el instalador. Suele tardar unos 10 minutos; espero aquí…'); told = true; }
    await wait(30000);
  }
}
async function download(commit) {
  const found = await release(commit);
  const link = name => (found.assets || []).find(a => a.name === name)?.browser_download_url || fail('Falta ' + name + ' en la publicación.');
  const sums = await (await get(link('SHA256-setup.txt'), '*/*')).text();
  const expected = (sums.match(/[0-9a-f]{64}/i) || [])[0];
  if (!expected) fail('La publicación no trae la huella del instalador.');
  say('Descargando el instalador…');
  const response = await get(link('ConfigMiPC-Setup.exe'), '*/*');
  if (!response.ok) fail(`No se pudo descargar (${response.status}).`);
  const data = Buffer.from(await response.arrayBuffer());
  if (crypto.createHash('sha256').update(data).digest('hex').toLowerCase() !== expected.toLowerCase())
    fail('El instalador descargado no coincide con el publicado. No se abre.');
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'ConfigMiPC-instalar-'));
  const file = path.join(folder, 'ConfigMiPC-Setup.exe');
  fs.writeFileSync(file, data);
  say('Instalador comprobado.');
  return file;
}
function running() {
  const script = "Get-Process -Name ConfigMiPC -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.Id + '|' + [string]($_.MainWindowHandle -ne 0) + '|' + [string]$_.Path }";
  const r = spawnSync('powershell.exe', ['-NoLogo', '-NoProfile', '-NonInteractive', '-Command', script], { encoding: 'utf8', windowsHide: true });
  return (r.stdout || '').split(/\r?\n/).filter(Boolean).map(l => { const [id, window, ...file] = l.split('|'); return { id, window: window === 'True', file: file.join('|') }; });
}
async function closeApp() {
  for (let told = false; running().some(p => p.window); await wait(1000))
    if (!told) { say('Cierra la ventana de ConfigMiPC para poder instalar. Espero aquí…'); told = true; }
  const guard = running()[0];
  if (guard && guard.file) {
    say('Cerrando el icono junto al reloj; volverá al abrir la app…');
    spawnSync(guard.file, ['--prepare-update'], { windowsHide: true, timeout: 120000 });
  }
  if (running().length > 0) fail('ConfigMiPC sigue abierto. Ciérralo desde el icono junto al reloj y repite el comando.');
}
(async () => {
  if (process.platform !== 'win32') fail('Este comando solo funciona en Windows.');
  let setup = local && path.resolve(local);
  if (!setup) {
    update();
    const commit = git('rev-parse', 'HEAD').stdout.trim();
    if (!/^[0-9a-f]{40}$/.test(commit)) fail('No se pudo leer la versión del proyecto.');
    setup = await download(commit);
  }
  await closeApp();
  if (silent) {
    const r = spawnSync(setup, ['/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'], { stdio: 'inherit', timeout: 180000 });
    process.exit(r.status === null ? 1 : r.status);
  }
  say('Abriendo el instalador. Pulsa «Instalar» y listo.');
  const child = spawn(setup, ['/SP-'], { detached: true, stdio: 'ignore' });
  child.on('error', e => fail('No se pudo abrir el instalador: ' + e.message));
  child.on('spawn', () => { child.unref(); setTimeout(() => process.exit(0), 1500); });
})().catch(e => fail(e.message));
