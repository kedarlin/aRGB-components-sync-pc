const { app, BrowserWindow, shell } = require('electron');
const { spawn } = require('child_process');
const fs = require('fs');
const http = require('http');
const net = require('net');
const path = require('path');

const BACKEND_URL = 'http://127.0.0.1:5000';
const OPENRGB_PORT = Number(process.env.OPENRGB_PORT || 6742);

let mainWindow;
let backend;
let openrgb;

const isPortOpen = (port) =>
  new Promise((resolve) => {
    const socket = net.connect({ host: '127.0.0.1', port });
    socket.setTimeout(1000);
    socket.once('connect', () => { socket.destroy(); resolve(true); });
    socket.once('timeout', () => { socket.destroy(); resolve(false); });
    socket.once('error', () => resolve(false));
  });

const waitForPort = async (port, timeoutMs) => {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (await isPortOpen(port)) return true;
    await new Promise((r) => setTimeout(r, 250));
  }
  return false;
};

// Reuse an OpenRGB the user already runs (GUI or service); a second instance would
// fight it for the same hardware. Otherwise start the bundled copy headless.
const ensureOpenRGB = async () => {
  if (await isPortOpen(OPENRGB_PORT)) {
    console.log(`Using existing OpenRGB on port ${OPENRGB_PORT}`);
    return;
  }

  const exe = app.isPackaged
    ? path.join(process.resourcesPath, 'openrgb', 'OpenRGB.exe')
    : path.join(__dirname, 'vendor', 'openrgb', 'OpenRGB.exe');
  if (!fs.existsSync(exe)) {
    console.error(`Bundled OpenRGB not found at ${exe}`);
    return;
  }

  // own config dir so we never touch a separate OpenRGB install's settings;
  // OpenRGB silently exits (code 0) if it doesn't exist yet
  const configDir = path.join(app.getPath('userData'), 'openrgb');
  fs.mkdirSync(configDir, { recursive: true });

  openrgb = spawn(
    exe,
    [
      '--server',
      '--server-host', '127.0.0.1',
      '--server-port', String(OPENRGB_PORT),
      '--config', configDir,
      '--noautoconnect',
    ],
    { windowsHide: true }
  );
  openrgb.on('error', (err) => console.error('OpenRGB failed to start:', err));
  openrgb.on('exit', (code) => {
    console.error(`Bundled OpenRGB exited with code ${code}`);
    openrgb = null;
  });

  if (!(await waitForPort(OPENRGB_PORT, 20000))) {
    console.error('Bundled OpenRGB did not open its SDK port in time');
  }
};

const startBackend = () => {
  const env = { ...process.env, OPENRGB_PORT: String(OPENRGB_PORT) };
  let command;
  let args = [];

  if (app.isPackaged) {
    // Program Files isn't writable, so settings live in %APPDATA%\RGB Visualizer
    env.RGB_DATA_DIR = app.getPath('userData');
    env.RGB_UI_DIR = path.join(process.resourcesPath, 'ui');
    command = path.join(process.resourcesPath, 'backend', 'server.exe');
  } else {
    command = path.join(__dirname, '..', '.venv', 'Scripts', 'python.exe');
    args = [path.join(__dirname, '..', 'backend', 'server.py')];
  }

  backend = spawn(command, args, { env, windowsHide: true });
  backend.stdout.on('data', (data) => console.log(`backend: ${data}`));
  backend.stderr.on('data', (data) => console.error(`backend: ${data}`));
  backend.on('error', (err) => console.error('backend failed to start:', err));
};

// Poll instead of a fixed delay: startup time varies, and the UI shows its own
// "can't reach backend" banner if this gives up
const waitForBackend = (timeoutMs = 15000) =>
  new Promise((resolve) => {
    const deadline = Date.now() + timeoutMs;
    const attempt = () => {
      http
        .get(`${BACKEND_URL}/api/status`, (res) => {
          res.resume();
          resolve();
        })
        .on('error', () => {
          if (Date.now() > deadline) resolve();
          else setTimeout(attempt, 250);
        });
    };
    attempt();
  });

const createWindow = () => {
  mainWindow = new BrowserWindow({
    width: 1000,
    height: 700,
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
    },
  });

  // Links like "Get PawnIO" open in the user's browser, never in a new app window
  mainWindow.webContents.setWindowOpenHandler(({ url }) => {
    if (url.startsWith('https://')) shell.openExternal(url);
    return { action: 'deny' };
  });

  mainWindow.loadURL(app.isPackaged ? BACKEND_URL : 'http://localhost:3000');
  mainWindow.on('closed', () => (mainWindow = null));

  if (!app.isPackaged) {
    mainWindow.webContents.openDevTools();
  }
};

app.whenReady().then(async () => {
  await ensureOpenRGB();
  startBackend();
  await waitForBackend();
  createWindow();
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') {
    app.quit();
  }
});

app.on('will-quit', () => {
  if (backend) backend.kill();
  if (openrgb) openrgb.kill(); // only set when we started it ourselves
});

app.on('activate', () => {
  if (mainWindow === null) {
    createWindow();
  }
});
