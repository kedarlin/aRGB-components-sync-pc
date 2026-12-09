import React from 'react';
import { FiPower } from 'react-icons/fi';
import BassVisualizerBar from './BassVisualizerBar';
import ConflictBanners from './ConflictBanners';
import '../styles/Dashboard.css';

function Dashboard({
  brightness,
  bassLevel,
  peakLevel,
  visualizerRunning,
  error,
  conflicts,
  conflictBusy,
  conflictError,
  onConflictAction,
  onBrightnessChange,
  onToggleVisualizer,
  loading
}) {
  return (
    <div className="dashboard">
      {error && <div className="error-banner">⚠️ {error}</div>}
      <ConflictBanners
        software={conflicts}
        busyId={conflictBusy}
        error={conflictError}
        onAction={onConflictAction}
      />

      {/* Status Section */}
      <div className="status-section">
        <div className="status-card">
          <h3>Status</h3>
          <div className="status-info">
            <div className="status-item">
              <span className="label">Visualizer:</span>
              <span className={`value ${visualizerRunning ? 'active' : 'inactive'}`}>
                {visualizerRunning ? '🎵 Active' : '⏸️ Inactive'}
              </span>
            </div>
            <div className="status-item">
              <span className="label">Brightness:</span>
              <span className="value">{brightness}%</span>
            </div>
          </div>
        </div>
      </div>

      {/* Visualizer Section */}
      <div className="visualizer-section">
        <div className="visualizer-card">
          <h3>🎵 Audio Visualization</h3>

          {/* Bass Meter */}
          <div className="bass-meter">
            <BassVisualizerBar
              level={bassLevel}
              peak={peakLevel}
            />
          </div>

          {/* Control Button */}
          <button
            className={`btn-visualizer ${visualizerRunning ? 'active' : ''}`}
            onClick={onToggleVisualizer}
            disabled={loading}
          >
            <FiPower size={20} />
            <span>{visualizerRunning ? 'Stop' : 'Start'} Visualizer</span>
          </button>
        </div>
      </div>

      {/* Control Section */}
      <div className="control-section">
        <div className="control-card">
          <h3>🎚️ Brightness Control</h3>
          {visualizerRunning && (
            <p className="brightness-hint">Caps the visualizer's brightness while it runs</p>
          )}

          <div className="brightness-control">
            <div className="brightness-info">
              <span className="label">Fan Brightness</span>
              <div className="brightness-display">
                <div
                  className="brightness-preview"
                  style={{
                    backgroundColor: `rgb(${Math.round(255 * brightness / 100)}, ${Math.round(3 * brightness / 100)}, ${Math.round(255 * brightness / 100)})`
                  }}
                ></div>
                <span className="brightness-percent">{brightness}%</span>
              </div>
            </div>

            <input
              type="range"
              min="0"
              max="4"
              step="1"
              value={[0, 25, 50, 75, 100].indexOf(brightness)}
              onChange={(e) => {
                const steps = [0, 25, 50, 75, 100];
                onBrightnessChange(steps[parseInt(e.target.value)]);
              }}
              className="brightness-slider"
            />

            <div className="brightness-labels">
              <span>0%</span>
              <span>25%</span>
              <span>50%</span>
              <span>75%</span>
              <span>100%</span>
            </div>
          </div>
        </div>
      </div>

      {/* Stats Section */}
      <div className="stats-section">
        <div className="stat-item">
          <h4>Current Bass Level</h4>
          <div className="stat-value">{(bassLevel * 100).toFixed(1)}%</div>
        </div>
        <div className="stat-item">
          <h4>Peak Level</h4>
          <div className="stat-value">{(peakLevel * 100).toFixed(1)}%</div>
        </div>
      </div>
    </div>
  );
}

export default Dashboard;
