"""
RGB Visualizer API Server
Serves Electron app requests for RGB control and audio visualization
"""
import json
import os
import sys
import threading
import time
from pathlib import Path
from flask import Flask, jsonify, request
from openrgb import OpenRGBClient
from openrgb.utils import RGBColor
import numpy as np
import soundcard as sc
import warnings

import conflicts

# stdout is block-buffered when piped (Electron, background shells), which hid every error
sys.stdout.reconfigure(line_buffering=True)

# Configuration
HOST, PORT = "127.0.0.1", int(os.environ.get("OPENRGB_PORT", 6742))
BASE_COLOR = (255, 3, 255)
LEVELS = [0, 10, 25, 50, 75, 100]
GAMMA = 2.0

# Audio settings
FPS = 40
SAMPLE_RATE = 48000
FFT_SIZE = 2048
CHUNK = 512
BASS_HZ = (20, 150)
MIN_BRIGHTNESS = 0.06
PULSE_THRESHOLD = 0.35
PULSE_CURVE = 1.5
DECAY = 0.82
PEAK_DECAY = 0.995
PEAK_FLOOR = 0.5

# The packaged app sets both: Program Files isn't writable, and serving the built UI from
# here keeps page and API on one origin (no CORS). In dev, the React dev server proxies /api.
DATA_DIR = Path(os.environ.get("RGB_DATA_DIR", Path(__file__).parent))
DATA_DIR.mkdir(parents=True, exist_ok=True)
SETTINGS_FILE = DATA_DIR / "settings.json"
UI_DIR = os.environ.get("RGB_UI_DIR")

app = Flask(__name__, static_folder=UI_DIR, static_url_path="")

if UI_DIR:
    @app.route("/")
    def index():
        return app.send_static_file("index.html")

# Global state
class AppState:
    def __init__(self):
        self.settings = self._load_settings()
        self.brightness = self.settings.get("brightness", 100)
        self.visualizer_running = False
        self.bass_level = 0.0
        self.peak_level = 0.0
        self.error = None
        self.fans = Fans(self.settings)
        self.stop_event = None
        self.renderer = None

    def _load_settings(self):
        try:
            return json.loads(SETTINGS_FILE.read_text())
        except:
            return {
                "auto_start": False,
                "tray_behavior": "minimize",  # minimize, hide, close
                "brightness": 100
            }

    def save_settings(self):
        SETTINGS_FILE.write_text(json.dumps(self.settings))

def describe(e):
    # OpenRGBDisconnected and friends carry no message, so fall back to the type name
    return f"{type(e).__name__}: {e}" if str(e) else type(e).__name__

# RGB Control
def zone_key(device, zone):
    # serial survives moving a USB device to another port; location is the fallback
    return f"{device.name}|{device.metadata.serial or device.metadata.location}|{zone.name}"

def _zone_limits(device):
    # openrgb-python keeps leds_min/leds_max only on the raw device data
    return zip(device.zones, device.data.zones)

class Fans:
    """OpenRGB connection plus the zones being driven: the user's picks, or every lit zone."""

    def __init__(self, settings):
        self.settings = settings
        self.client = None
        self.zones = None
        self.lock = threading.Lock()

    def _connect_client(self):
        if self.client is None:
            try:
                self.client = OpenRGBClient(HOST, PORT, name="rgb-visualizer")
            except OSError as e:
                raise RuntimeError(f"Can't reach OpenRGB on port {PORT}") from e

    def _apply_saved_sizes(self):
        # A fresh or separate OpenRGB config starts every addressable header at 0 LEDs
        sizes = self.settings.get("zone_sizes", {})
        for device in self.client.devices:
            for zone, limits in _zone_limits(device):
                size = sizes.get(zone_key(device, zone))
                if size is not None and limits.leds_min != limits.leds_max and len(zone.leds) != size:
                    zone.resize(size)

    def _resolve_zones(self):
        self._connect_client()
        if not self.client.devices:
            raise RuntimeError("OpenRGB found no RGB devices")
        self._apply_saved_sizes()
        targets = self.settings.get("targets")
        zones = []
        for device in self.client.devices:
            picked = []
            for zone in device.zones:
                key = zone_key(device, zone)
                if zone.leds and (targets is None or key in targets):
                    picked.append(zone)
            if picked:
                device.set_custom_mode()
                zones.extend(picked)
        if not zones:
            raise RuntimeError("No lighting zones selected. Open Devices to pick some or set LED counts.")
        self.zones = zones

    def set_color(self, rgb, fast=False):
        with self.lock:
            for attempt in range(2):
                try:
                    if self.zones is None:
                        self._resolve_zones()
                    color = RGBColor(*rgb)
                    for zone in self.zones:
                        zone.set_colors([color] * len(zone.leds), fast=fast)
                    return
                except Exception as e:
                    self.close()
                    if attempt == 1:
                        print(f"OpenRGB error: {describe(e)}")
                        raise

    def list_devices(self):
        with self.lock:
            try:
                self._connect_client()
                self.client.update()  # picks up devices plugged in after we connected
                self._apply_saved_sizes()
            except Exception:
                self.close()
                raise
            self.zones = None
            targets = self.settings.get("targets")
            return [{
                "name": d.name,
                "type": d.type.name.replace("_", " ").title(),
                "zones": [{
                    "key": zone_key(d, z),
                    "name": z.name,
                    "leds": len(z.leds),
                    "min": limits.leds_min,
                    "max": limits.leds_max,
                    "resizable": limits.leds_min != limits.leds_max,
                    "selected": bool(z.leds) and (targets is None or zone_key(d, z) in targets),
                } for z, limits in _zone_limits(d)],
            } for d in self.client.devices]

    def set_targets(self, keys):
        with self.lock:
            self.settings["targets"] = keys
            self.zones = None

    def set_zone_size(self, key, size):
        with self.lock:
            try:
                self._connect_client()
                for d in self.client.devices:
                    for z, limits in _zone_limits(d):
                        if zone_key(d, z) != key:
                            continue
                        if limits.leds_min == limits.leds_max:
                            raise ValueError(f'"{z.name}" has a fixed LED count')
                        if not limits.leds_min <= size <= limits.leds_max:
                            raise ValueError(f"LED count must be between {limits.leds_min} and {limits.leds_max}")
                        z.resize(size)
                        self.settings.setdefault("zone_sizes", {})[key] = size
                        self.zones = None
                        return
            except ValueError:
                raise
            except Exception:
                self.close()
                raise
            raise ValueError("That zone no longer exists. Refresh the device list.")

    def close(self):
        try:
            if self.client:
                self.client.disconnect()
        except:
            pass
        self.client = self.zones = None

def scaled_color(percent):
    factor = (percent / 100) ** GAMMA
    return tuple(round(c * factor) for c in BASE_COLOR)

state = AppState()

# Audio Analysis
class AudioBuffer:
    def __init__(self):
        self._samples = np.zeros(FFT_SIZE, dtype=np.float32)
        self._last_write = 0.0
        self._lock = threading.Lock()

    def push(self, mono):
        n = len(mono)
        with self._lock:
            self._samples = np.roll(self._samples, -n)
            self._samples[-n:] = mono
            self._last_write = time.monotonic()

    def snapshot(self):
        with self._lock:
            return self._samples.copy(), self._last_write

class BassPulse:
    def __init__(self):
        self.window = np.hanning(FFT_SIZE).astype(np.float32)
        self.freqs = np.fft.rfftfreq(FFT_SIZE, 1 / SAMPLE_RATE)
        self.bass_mask = (self.freqs >= BASS_HZ[0]) & (self.freqs < BASS_HZ[1])
        self.bass_peak = PEAK_FLOOR
        self.level = 0.0
        self.color = np.array(BASE_COLOR, dtype=np.float32)
        self.out = self.color.copy()
        self.silent_since = None

    def frame(self, samples, last_write):
        now = time.monotonic()
        rms = float(np.sqrt(np.mean(samples[-CHUNK:] ** 2)))
        silent = rms < 0.002 or (now - last_write) > 0.2

        if silent:
            self.silent_since = self.silent_since or now
        else:
            self.silent_since = None

        if self.silent_since and now - self.silent_since > 1.5:
            self.level = 0.0
            self.out += (self.color - self.out) * 0.06
            return tuple(int(c) for c in self.out), 0.0

        spectrum = np.abs(np.fft.rfft(samples * self.window))
        bass = float(np.sqrt(np.mean(spectrum[self.bass_mask] ** 2)))

        self.bass_peak = max(bass, self.bass_peak * PEAK_DECAY, PEAK_FLOOR)
        b = bass / self.bass_peak

        pulse = np.clip((b - PULSE_THRESHOLD) / (1 - PULSE_THRESHOLD), 0, 1) ** PULSE_CURVE
        self.level = pulse if pulse > self.level else self.level * DECAY

        v = MIN_BRIGHTNESS + (1 - MIN_BRIGHTNESS) * self.level
        self.out = self.color * v
        return tuple(int(c) for c in self.out), self.level

# API Routes
@app.route('/api/status', methods=['GET'])
def status():
    return jsonify({
        "brightness": state.brightness,
        "visualizer_running": state.visualizer_running,
        "bass_level": state.bass_level,
        "peak_level": state.peak_level,
        "error": state.error
    })

@app.route('/api/brightness', methods=['POST'])
def set_brightness():
    percent = max(0, min(100, int(request.json.get('brightness', 100))))

    # While the visualizer runs, brightness is its ceiling: the render loop applies it next frame
    if not state.visualizer_running:
        try:
            state.fans.set_color(scaled_color(percent))
        except Exception as e:
            state.error = f"Couldn't set fan brightness: {describe(e)}"
            print(state.error)
            return jsonify({"success": False, "error": state.error}), 500

    state.brightness = percent
    state.settings['brightness'] = percent
    state.save_settings()
    state.error = None
    return jsonify({"success": True, "brightness": percent})

@app.route('/api/visualizer/start', methods=['POST'])
def start_visualizer():
    if state.visualizer_running:
        return jsonify({"success": False, "error": "Visualizer is already running"}), 409

    # A fresh Event per run: a capture thread still blocked from the previous run
    # (WASAPI sends nothing during silence) sees its own stop and exits instead of rejoining
    stop = threading.Event()
    buf = AudioBuffer()
    state.stop_event = stop
    state.error = None
    state.visualizer_running = True
    threading.Thread(target=_audio_loop, args=(buf, stop), daemon=True).start()
    state.renderer = threading.Thread(target=_visualizer_loop, args=(buf, stop), daemon=True)
    state.renderer.start()
    return jsonify({"success": True})

@app.route('/api/visualizer/stop', methods=['POST'])
def stop_visualizer():
    if state.visualizer_running:
        state.stop_event.set()
        state.visualizer_running = False
        state.renderer.join(timeout=2)  # it restores the static brightness color on exit
    state.bass_level = 0.0
    return jsonify({"success": True, "error": state.error})

@app.route('/api/settings', methods=['GET'])
def get_settings():
    return jsonify(state.settings)

@app.route('/api/settings', methods=['PUT'])
def update_settings():
    # Only panel-editable keys: the Settings panel sends back the whole object it loaded,
    # which would otherwise overwrite newer device picks and LED counts
    data = request.json
    for key in ("auto_start", "tray_behavior"):
        if key in data:
            state.settings[key] = data[key]
    state.save_settings()
    return jsonify({"success": True})

def _relight():
    # Light newly picked/resized zones right away; the visualizer picks them up on its own
    if state.visualizer_running:
        return None
    try:
        state.fans.set_color(scaled_color(state.brightness))
        state.error = None
        return None
    except Exception as e:
        state.error = f"Couldn't light the selected zones: {describe(e)}"
        return state.error

@app.route('/api/devices', methods=['GET'])
def list_devices():
    try:
        return jsonify({"devices": state.fans.list_devices(),
                        "all_selected": state.settings.get("targets") is None})
    except Exception as e:
        return jsonify({"error": describe(e)}), 503

@app.route('/api/devices/selection', methods=['PUT'])
def set_selection():
    targets = request.json.get('targets')
    if targets is not None and not (isinstance(targets, list) and all(isinstance(t, str) for t in targets)):
        return jsonify({"success": False, "error": "targets must be a list of zone keys or null"}), 400
    state.fans.set_targets(targets)
    state.save_settings()
    error = _relight()
    return jsonify({"success": error is None, "error": error})

@app.route('/api/devices/zone-size', methods=['POST'])
def set_zone_size():
    data = request.json
    try:
        state.fans.set_zone_size(str(data['key']), int(data['size']))
    except (KeyError, TypeError, ValueError) as e:
        return jsonify({"success": False, "error": str(e)}), 400
    except Exception as e:
        return jsonify({"success": False, "error": describe(e)}), 503
    state.save_settings()
    error = _relight()
    return jsonify({"success": error is None, "error": error})

def _conflicts_response(error=None, status_code=200):
    software = conflicts.scan(state.settings)
    state.save_settings()
    return jsonify({
        "success": error is None,
        "error": error,
        "software": software,
        "ignored": [{"id": i, "name": conflicts.BY_ID[i]["name"]}
                    for i in state.settings.get("ignored_software", []) if i in conflicts.BY_ID],
    }), status_code

@app.route('/api/conflicts', methods=['GET'])
def list_conflicts():
    return _conflicts_response()

@app.route('/api/conflicts/<software_id>/<action>', methods=['POST'])
def conflict_action(software_id, action):
    if software_id not in conflicts.BY_ID or action not in ("pause", "resume", "ignore", "unignore"):
        return jsonify({"success": False, "error": "Unknown software or action"}), 404
    ignored = set(state.settings.get("ignored_software", []))
    try:
        if action == "pause":
            conflicts.pause(software_id, state.settings)
        elif action == "resume":
            conflicts.resume(software_id, state.settings)
        elif action == "ignore":
            state.settings["ignored_software"] = sorted(ignored | {software_id})
        else:
            state.settings["ignored_software"] = sorted(ignored - {software_id})
    except Exception as e:
        return _conflicts_response(describe(e) if not isinstance(e, RuntimeError) else str(e))
    return _conflicts_response()

def _fail(stop, message):
    # Either loop failing ends the whole run, and the UI sees why instead of a fake "Active"
    print(message)
    if not stop.is_set():
        stop.set()
        state.visualizer_running = False
        state.bass_level = 0.0
        state.error = message

def _audio_loop(buf, stop):
    warnings.filterwarnings("ignore")
    try:
        speaker = sc.default_speaker()
        loopback = sc.get_microphone(id=str(speaker.name), include_loopback=True)
        print(f"Listening to: {speaker.name}")
        with loopback.recorder(samplerate=SAMPLE_RATE, channels=2, blocksize=CHUNK) as rec:
            while not stop.is_set():
                data = rec.record(numframes=CHUNK)
                buf.push(data.mean(axis=1).astype(np.float32))
    except Exception as e:
        _fail(stop, f"Audio capture stopped: {describe(e)}")

def _visualizer_loop(buf, stop):
    effect = BassPulse()
    period = 1 / FPS
    next_tick = time.perf_counter()
    last_sent = None

    try:
        while not stop.is_set():
            effect.color = np.array(scaled_color(state.brightness), dtype=np.float32)
            samples, last_write = buf.snapshot()
            rgb, level = effect.frame(samples, last_write)
            if rgb != last_sent:
                # fast=True skips re-reading the whole device after every frame
                state.fans.set_color(rgb, fast=True)
                last_sent = rgb
            state.bass_level = level
            state.peak_level = effect.bass_peak

            next_tick += period
            delay = next_tick - time.perf_counter()
            if delay > 0:
                time.sleep(delay)
            else:
                next_tick = time.perf_counter()
        state.fans.set_color(scaled_color(state.brightness))
    except Exception as e:
        _fail(stop, f"Visualizer stopped: {describe(e)}")

if __name__ == "__main__":
    app.run(host="127.0.0.1", port=5000, debug=False)
