import React from 'react';
import '../styles/BassVisualizerBar.css';

function BassVisualizerBar({ level, peak }) {
  const bars = Array.from({ length: 20 }).map((_, i) => {
    const normalizedLevel = level * 100;
    const barHeight = Math.max(0, Math.min(100, normalizedLevel - (i * 5)));
    const hue = 300 + (i * 1.5); // Purple to pink gradient

    return (
      <div
        key={i}
        className="visualizer-bar"
        style={{
          height: `${barHeight}%`,
          backgroundColor: `hsl(${hue}, 100%, 50%)`,
          boxShadow: barHeight > 0 ? `0 0 10px hsl(${hue}, 100%, 50%)` : 'none'
        }}
      ></div>
    );
  });

  return (
    <div className="bass-visualizer">
      <div className="bars-container">
        {bars}
      </div>
      <div className="peak-line" style={{ bottom: `${peak * 100}%` }}></div>
    </div>
  );
}

export default BassVisualizerBar;
