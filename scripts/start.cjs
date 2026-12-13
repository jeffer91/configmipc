#!/usr/bin/env node
// npm start: compile ConfigMiPC from this folder and open it directly.
// It does not look for Releases or Actions artifacts, does not publish a
// single-file EXE and does not touch the portable runtime folder. The build is
// marked as development (-p:ConfigMiPCDevelopment=true), so the app never
// starts Guardian from it and never lets the internal updater replace it.
//
//   npm start                 compile (incremental) and open the app
//   npm run verify            compile and walk all screens without clicking (--verify-ui)
//   npm start -- <args>       extra arguments are passed to ConfigMiPC.exe
'use strict';

const { spawn, spawnSync } = require('child_process');
const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..');
const project = path.join(root, 'src', 'ConfigMiPC', 'ConfigMiPC.csproj');
const exe = path.join(root, 'src', 'ConfigMiPC', 'bin', 'Debug', 'net10.0-windows', 'ConfigMiPC.exe');
const appArgs = process.argv.slice(2);
const verifying = appArgs.includes('--verify-ui');

function fail(message, code = 1) {
  console.error('\n[ConfigMiPC] ' + message);
  process.exit(code);
}

function info(message) {
  console.log('[ConfigMiPC] ' + message);
}

if (process.platform !== 'win32') fail('ConfigMiPC es una aplicación de Windows; npm start solo funciona en Windows.');
if (!fs.existsSync(project)) fail('No se encontró ' + path.relative(root, project) + '. Ejecuta npm start desde la carpeta del repositorio.');

// 1. .NET 10 SDK.
const sdks = spawnSync('dotnet', ['--list-sdks'], { encoding: 'utf8', windowsHide: true });
if (sdks.error || sdks.status !== 0) {
  fail('No se encontró .NET. Instala el SDK de .NET 10 una sola vez y abre una terminal nueva:\n' +
    '  winget install --id Microsoft.DotNet.SDK.10 --exact');
}
if (!/^10\./m.test(sdks.stdout || '')) {
  fail('Falta el SDK de .NET 10 (instalados: ' + ((sdks.stdout || '').trim().split(/\r?\n/).map(l => l.split(' ')[0]).join(', ') || 'ninguno') + ').\n' +
    '  winget install --id Microsoft.DotNet.SDK.10 --exact');
}

// 2. An open ConfigMiPC window would block the build (file in use) or refuse a
//    second instance. Detect it before compiling and say exactly what to do.
function openWindows() {
  const script = "Get-Process -Name ConfigMiPC -ErrorAction SilentlyContinue | " +
    "Where-Object { $_.MainWindowHandle -ne 0 } | " +
    "ForEach-Object { [string]$_.Id + '|' + [string]$_.Path }";
  const r = spawnSync('powershell.exe', ['-NoLogo', '-NoProfile', '-NonInteractive', '-Command', script],
    { encoding: 'utf8', windowsHide: true });
  if (r.error || r.status !== 0) return [];
  return (r.stdout || '').split(/\r?\n/).filter(Boolean).map(line => {
    const i = line.indexOf('|');
    return { pid: line.slice(0, i), file: line.slice(i + 1) };
  });
}
const running = openWindows();
if (running.length > 0) {
  const same = running.find(p => p.file && p.file.toLowerCase() === exe.toLowerCase());
  const where = same ? 'desde este proyecto' : 'desde ' + (running[0].file || 'otra carpeta');
  const message = 'ConfigMiPC ya está abierto ' + where + ' (PID ' + (same || running[0]).pid + ').\n' +
    '  Ciérralo y vuelve a ejecutar npm start para abrir la versión con tus cambios.';
  if (verifying) fail(message);
  info(message);
  process.exit(0);
}

// 3. Incremental build: only the first run or changed files take noticeable time.
info('Compilando (modo desarrollo)...');
const build = spawnSync('dotnet', ['build', project, '-c', 'Debug', '-nologo', '-v:minimal', '-clp:NoSummary',
  '-p:ConfigMiPCDevelopment=true'], { cwd: root, stdio: 'inherit', windowsHide: true });
if (build.error) fail('No se pudo ejecutar dotnet: ' + build.error.message);
if (build.status !== 0) fail('La compilación falló (código ' + build.status + '). Revisa los errores de arriba.', build.status || 1);
if (!fs.existsSync(exe)) fail('La compilación terminó pero no se encontró ' + path.relative(root, exe) + '.');

// 4. Open the app and keep the terminal attached until it closes, like Electron.
info(verifying ? 'Recorriendo pantallas (--verify-ui)...' : 'Abriendo ConfigMiPC. Cierra la ventana para terminar.');
const app = spawn(exe, appArgs, { cwd: path.dirname(exe), stdio: 'inherit' });
let timer = null;
if (verifying) {
  timer = setTimeout(() => {
    app.kill();
    fail('La verificación de pantallas excedió 180 segundos.');
  }, 180000);
}
app.on('error', err => fail('No se pudo abrir ConfigMiPC.exe: ' + err.message));
app.on('exit', (code, signal) => {
  if (timer) clearTimeout(timer);
  if (signal) fail('ConfigMiPC terminó por la señal ' + signal + '.');
  if (code !== 0) {
    fail('ConfigMiPC terminó con código ' + code + '. Si no llegó a abrir, revisa %LOCALAPPDATA%\\ConfigMiPC\\startup-error.log.', code || 1);
  }
  if (verifying) info('PASS: navegación de todas las pantallas en la compilación de npm start.');
  process.exit(0);
});
