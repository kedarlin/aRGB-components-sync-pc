"""Detect vendor RGB software that fights us for the same lights, and pause/resume it.

Lighting hardware obeys whichever program wrote last, so a vendor service that keeps
re-applying its own profile will override the visualizer at random moments.
"""
import base64
import json
import subprocess

CREATE_NO_WINDOW = 0x08000000
ERROR_CANCELLED = 1223  # the user said No to the UAC prompt

# MSI names verified on a real MSI Center install; ASUS names from SignalRGB's docs; the rest
# are each vendor's main app executable. Services run as SYSTEM and need admin to stop;
# processes run as the user and can be closed directly.
SOFTWARE = [
    {"id": "msi", "name": "MSI Mystic Light",
     "services": ["Mystic_Light_Service", "LightKeeperService"], "processes": ["LEDKeeper2"]},
    {"id": "asus", "name": "ASUS Armoury Crate / Aura",
     "services": ["LightingService", "ArmouryCrateControlInterface"], "processes": []},
    {"id": "corsair", "name": "Corsair iCUE", "services": [], "processes": ["iCUE"]},
    {"id": "logitech", "name": "Logitech G HUB", "services": [], "processes": ["lghub"]},
    {"id": "nzxt", "name": "NZXT CAM", "services": [], "processes": ["NZXT CAM"]},
    {"id": "gigabyte", "name": "Gigabyte RGB Fusion", "services": [], "processes": ["RGBFusion"]},
    {"id": "signalrgb", "name": "SignalRGB", "services": [], "processes": ["SignalRgb"]},
]
BY_ID = {s["id"]: s for s in SOFTWARE}


def _ps_list(names):
    return ",".join("'" + n.replace("'", "''") + "'" for n in names)


def _powershell(script, timeout=60):
    # PowerShell rather than sc.exe/tasklist: their text output is localized on non-English Windows
    return subprocess.run(
        ["powershell", "-NoProfile", "-NonInteractive", "-Command", script],
        capture_output=True, text=True, timeout=timeout, creationflags=CREATE_NO_WINDOW,
    )


def _powershell_elevated(script):
    encoded = base64.b64encode(script.encode("utf-16-le")).decode()
    launcher = (
        "try { $p = Start-Process powershell -Verb RunAs -Wait -PassThru -WindowStyle Hidden "
        f"-ArgumentList '-NoProfile','-NonInteractive','-EncodedCommand','{encoded}'; exit $p.ExitCode }} "
        f"catch {{ exit {ERROR_CANCELLED} }}"
    )
    result = _powershell(launcher, timeout=180)  # includes however long the user takes to answer UAC
    if result.returncode == ERROR_CANCELLED:
        raise RuntimeError("Windows admin permission was declined")
    if result.returncode != 0:
        raise RuntimeError(f"Windows couldn't stop or start the services (exit code {result.returncode})")


def _snapshot():
    services = [n for s in SOFTWARE for n in s["services"]]
    processes = [n for s in SOFTWARE for n in s["processes"]]
    script = (
        f"$s = @(Get-Service -Name {_ps_list(services)} -ErrorAction SilentlyContinue | "
        "ForEach-Object { @{ name = $_.Name; running = ($_.Status -eq 'Running') } }); "
        f"$p = @(Get-Process -Name {_ps_list(processes)} -ErrorAction SilentlyContinue | "
        "ForEach-Object { $_.ProcessName }); "
        "@{ services = $s; processes = $p } | ConvertTo-Json -Compress -Depth 3"
    )
    data = json.loads(_powershell(script).stdout or "{}")
    installed = {s["name"].lower(): s["running"] for s in data.get("services") or []}
    running_procs = {p.lower() for p in data.get("processes") or []}
    return installed, running_procs


def scan(settings):
    """Programs that are running or that we paused. Prunes pauses that ended (e.g. after a reboot)."""
    installed, running_procs = _snapshot()
    paused = set(settings.get("paused_software", []))
    ignored = set(settings.get("ignored_software", []))
    found = []
    for s in SOFTWARE:
        running_services = [n for n in s["services"] if installed.get(n.lower())]
        running = bool(running_services) or any(p.lower() in running_procs for p in s["processes"])
        if running:
            paused.discard(s["id"])
        if running or s["id"] in paused:
            found.append({
                "id": s["id"],
                "name": s["name"],
                "running": running,
                "paused": s["id"] in paused,
                "ignored": s["id"] in ignored,
                "needs_admin": bool(running_services),
                "can_resume": any(n.lower() in installed for n in s["services"]),
            })
    settings["paused_software"] = sorted(paused)
    return found


def pause(software_id, settings):
    s = BY_ID[software_id]
    installed, _ = _snapshot()
    services = [n for n in s["services"] if installed.get(n.lower())]
    stop_procs = (f"Stop-Process -Name {_ps_list(s['processes'])} -Force -ErrorAction SilentlyContinue"
                  if s["processes"] else "")
    if services:
        # one UAC prompt covers both, and also closes helper apps that run elevated
        _powershell_elevated(
            f"$ErrorActionPreference = 'Stop'; Stop-Service -Name {_ps_list(services)} -Force; {stop_procs}"
        )
    elif stop_procs:
        _powershell(stop_procs)
    settings["paused_software"] = sorted(set(settings.get("paused_software", [])) | {software_id})


def resume(software_id, settings):
    s = BY_ID[software_id]
    installed, _ = _snapshot()
    services = [n for n in s["services"] if n.lower() in installed]
    if services:
        _powershell_elevated(f"$ErrorActionPreference = 'Stop'; Start-Service -Name {_ps_list(services)}")
    settings["paused_software"] = sorted(set(settings.get("paused_software", [])) - {software_id})
