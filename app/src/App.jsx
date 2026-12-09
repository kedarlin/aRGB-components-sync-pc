import React, { useState, useEffect } from 'react';
import axios from 'axios';
import { FiCpu, FiSettings } from 'react-icons/fi';
import Dashboard from './components/Dashboard';
import DevicesPanel from './components/DevicesPanel';
import './App.css';

const API_URL = '/api';

function App() {
  const [brightness, setBrightness] = useState(100);
  const [visualizerRunning, setVisualizerRunning] = useState(false);
  const [bassLevel, setBassLevel] = useState(0);
  const [peakLevel, setPeakLevel] = useState(0);
  const [settings, setSettings] = useState({});
  const [panel, setPanel] = useState(null); // null (dashboard), 'settings' or 'devices'
  const togglePanel = (name) => setPanel(panel === name ? null : name);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);
  const [conflicts, setConflicts] = useState({ software: [], ignored: [] });
  const [conflictBusy, setConflictBusy] = useState(null); // id being paused/resumed
  const [conflictError, setConflictError] = useState(null);

  // Scanning for vendor RGB software spawns PowerShell (~1 s), so poll it slowly
  useEffect(() => {
    const load = async () => {
      try {
        const res = await axios.get(`${API_URL}/conflicts`);
        setConflicts(res.data);
      } catch (err) {
        console.error('Conflict scan error:', err);
      }
    };
    load();
    const interval = setInterval(load, 30000);
    return () => clearInterval(interval);
  }, []);

  const handleConflictAction = async (id, action) => {
    setConflictBusy(id);
    setConflictError(null);
    try {
      const res = await axios.post(`${API_URL}/conflicts/${id}/${action}`);
      setConflicts(res.data);
      if (!res.data.success) setConflictError(res.data.error);
    } catch (err) {
      setConflictError(err.response?.data?.error || err.message);
    }
    setConflictBusy(null);
  };

  // Fetch status every 100ms; the backend is the single source of truth for errors
  useEffect(() => {
    const interval = setInterval(async () => {
      try {
        const res = await axios.get(`${API_URL}/status`);
        setBrightness(res.data.brightness);
        setVisualizerRunning(res.data.visualizer_running);
        setBassLevel(res.data.bass_level);
        setPeakLevel(res.data.peak_level);
        setError(res.data.error);
      } catch (err) {
        setError("Can't reach the backend on port 5000. Is server.py running?");
      }
    }, 100);
    return () => clearInterval(interval);
  }, []);

  // Load settings on mount
  useEffect(() => {
    fetchSettings();
  }, []);

  const fetchSettings = async () => {
    try {
      const res = await axios.get(`${API_URL}/settings`);
      setSettings(res.data);
    } catch (err) {
      console.error('Settings fetch error:', err);
    }
  };

  const handleBrightnessChange = async (value) => {
    setBrightness(value);
    try {
      await axios.post(`${API_URL}/brightness`, { brightness: value });
    } catch (err) {
      console.error('Brightness error:', err);
    }
  };

  const toggleVisualizer = async () => {
    setLoading(true);
    try {
      if (visualizerRunning) {
        await axios.post(`${API_URL}/visualizer/stop`);
        setVisualizerRunning(false);
      } else {
        await axios.post(`${API_URL}/visualizer/start`);
        setVisualizerRunning(true);
      }
    } catch (err) {
      console.error('Visualizer toggle error:', err);
    }
    setLoading(false);
  };

  const handleSettingsUpdate = async (newSettings) => {
    try {
      await axios.put(`${API_URL}/settings`, newSettings);
      setSettings(newSettings);
      setPanel(null);
    } catch (err) {
      console.error('Settings update error:', err);
    }
  };

  return (
    <div className="app">
      <div className="header">
        <h1>🎵 RGB Visualizer</h1>
        <div className="header-buttons">
          <button className="btn-icon" onClick={() => togglePanel('devices')} title="Devices">
            <FiCpu size={20} />
          </button>
          <button className="btn-icon" onClick={() => togglePanel('settings')} title="Settings">
            <FiSettings size={20} />
          </button>
        </div>
      </div>

      <div className="container">
        {panel === 'devices' ? (
          <DevicesPanel apiUrl={API_URL} onClose={() => setPanel(null)} />
        ) : panel === 'settings' ? (
          <SettingsPanel
            settings={settings}
            hiddenWarnings={conflicts.ignored}
            onShowWarning={(id) => handleConflictAction(id, 'unignore')}
            onSave={handleSettingsUpdate}
            onClose={() => setPanel(null)}
          />
        ) : (
          <>
            <Dashboard
              brightness={brightness}
              bassLevel={bassLevel}
              peakLevel={peakLevel}
              visualizerRunning={visualizerRunning}
              error={error}
              conflicts={conflicts.software}
              conflictBusy={conflictBusy}
              conflictError={conflictError}
              onConflictAction={handleConflictAction}
              onBrightnessChange={handleBrightnessChange}
              onToggleVisualizer={toggleVisualizer}
              loading={loading}
            />
          </>
        )}
      </div>
    </div>
  );
}

// Settings Panel Component
function SettingsPanel({ settings, hiddenWarnings, onShowWarning, onSave, onClose }) {
  const [localSettings, setLocalSettings] = useState(settings);

  const handleChange = (key, value) => {
    setLocalSettings({ ...localSettings, [key]: value });
  };

  return (
    <div className="settings-panel">
      <h2>⚙️ Settings</h2>

      <div className="setting-item">
        <label>Auto-Start on Boot</label>
        <input
          type="checkbox"
          checked={localSettings.auto_start || false}
          onChange={(e) => handleChange('auto_start', e.target.checked)}
        />
      </div>

      <div className="setting-item">
        <label>Tray Behavior</label>
        <select
          value={localSettings.tray_behavior || 'minimize'}
          onChange={(e) => handleChange('tray_behavior', e.target.value)}
        >
          <option value="minimize">Minimize to Tray</option>
          <option value="hide">Hide to Background</option>
          <option value="close">Close to Tray</option>
        </select>
      </div>

      {hiddenWarnings.map((w) => (
        <div className="setting-item" key={w.id}>
          <label className="hidden-warnings">Warnings hidden for {w.name}</label>
          <button className="btn-small" onClick={() => onShowWarning(w.id)}>
            Show again
          </button>
        </div>
      ))}

      <div className="settings-buttons">
        <button className="btn-primary" onClick={() => onSave(localSettings)}>
          Save
        </button>
        <button className="btn-secondary" onClick={onClose}>
          Cancel
        </button>
      </div>
    </div>
  );
}

export default App;
