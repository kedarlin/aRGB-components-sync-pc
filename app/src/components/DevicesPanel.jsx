import React, { useCallback, useEffect, useState } from 'react';
import axios from 'axios';
import '../styles/DevicesPanel.css';

const PAWNIO_URL = 'https://pawnio.eu';

function DevicesPanel({ apiUrl, onClose }) {
  const [devices, setDevices] = useState(null);
  const [allSelected, setAllSelected] = useState(true);
  const [error, setError] = useState(null);
  const [drafts, setDrafts] = useState({}); // unsaved LED counts, keyed by zone key
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const res = await axios.get(`${apiUrl}/devices`);
      setDevices(res.data.devices);
      setAllSelected(res.data.all_selected);
      setDrafts({});
      setError(null);
    } catch (err) {
      setDevices([]);
      setError(err.response?.data?.error || "Couldn't load devices from OpenRGB");
    }
  }, [apiUrl]);

  useEffect(() => {
    load();
  }, [load]);

  // Every change goes straight to the backend, then the list reloads so it shows real state
  const run = async (request) => {
    setBusy(true);
    let message = null;
    try {
      const res = await request();
      if (res.data.success === false) message = res.data.error;
    } catch (err) {
      message = err.response?.data?.error || err.message;
    }
    await load();
    setError(message);
    setBusy(false);
  };

  const toggleZone = (zone) => {
    const keys = new Set(
      devices.flatMap((d) => d.zones.filter((z) => z.selected).map((z) => z.key))
    );
    if (keys.has(zone.key)) keys.delete(zone.key);
    else keys.add(zone.key);
    run(() => axios.put(`${apiUrl}/devices/selection`, { targets: [...keys] }));
  };

  const useAllZones = () =>
    run(() => axios.put(`${apiUrl}/devices/selection`, { targets: null }));

  const saveSize = (zone) =>
    run(() =>
      axios.post(`${apiUrl}/devices/zone-size`, { key: zone.key, size: Number(drafts[zone.key]) })
    );

  const draftChanged = (zone) =>
    drafts[zone.key] !== undefined &&
    drafts[zone.key] !== '' &&
    Number(drafts[zone.key]) !== zone.leds;

  return (
    <div className="settings-panel devices-panel">
      <h2>🔌 Devices</h2>
      <p className="devices-intro">
        Pick which lights follow the music. Addressable headers (ARGB) start at 0 LEDs:
        enter how many LEDs are connected, then Save. Check your fan or strip specs for the count.
      </p>

      {error && <div className="devices-error">⚠️ {error}</div>}

      {devices === null && <p className="devices-empty">Looking for devices…</p>}
      {devices !== null && devices.length === 0 && !error && (
        <p className="devices-empty">OpenRGB didn't find any RGB devices.</p>
      )}

      {devices?.map((device, i) => (
        <div className="device" key={`${i}-${device.name}`}>
          <div className="device-header">
            <span className="device-name">{device.name}</span>
            <span className="device-type">{device.type}</span>
          </div>

          {device.zones.map((zone) => (
            <div className="zone-row" key={zone.key}>
              <label className="zone-name">
                <input
                  type="checkbox"
                  checked={zone.selected}
                  disabled={busy || zone.leds === 0}
                  onChange={() => toggleZone(zone)}
                />
                {zone.name}
              </label>

              {zone.resizable ? (
                <span className="zone-size">
                  <input
                    type="number"
                    min={zone.min}
                    max={zone.max}
                    value={drafts[zone.key] ?? zone.leds}
                    disabled={busy}
                    onChange={(e) => setDrafts({ ...drafts, [zone.key]: e.target.value })}
                  />
                  <span>LEDs</span>
                  {draftChanged(zone) && (
                    <button className="btn-small" onClick={() => saveSize(zone)} disabled={busy}>
                      Save
                    </button>
                  )}
                </span>
              ) : (
                <span className="zone-leds">{zone.leds} LEDs</span>
              )}
            </div>
          ))}
        </div>
      ))}

      <p className="devices-help">
        Missing RAM or some motherboard lighting? Those need the free PawnIO driver, with
        OpenRGB running as administrator.{' '}
        <a href={PAWNIO_URL} target="_blank" rel="noreferrer">
          Get PawnIO
        </a>
      </p>

      <div className="settings-buttons">
        {!allSelected && (
          <button className="btn-secondary" onClick={useAllZones} disabled={busy}>
            Use all lit zones
          </button>
        )}
        <button className="btn-secondary" onClick={load} disabled={busy}>
          Refresh
        </button>
        <button className="btn-primary" onClick={onClose}>
          Done
        </button>
      </div>
    </div>
  );
}

export default DevicesPanel;
