import React from 'react';
import '../styles/ConflictBanners.css';

// Vendor RGB software (MSI Mystic Light, iCUE, ...) that may override our colors
function ConflictBanners({ software, busyId, error, onAction }) {
  const visible = software.filter((s) => s.paused || !s.ignored);
  if (visible.length === 0 && !error) return null;

  return (
    <div className="conflicts">
      {error && <div className="conflict-banner conflict-error">⚠️ {error}</div>}

      {visible.map((s) => {
        const busy = busyId === s.id;
        const waitLabel = s.needs_admin || s.can_resume ? 'Waiting for Windows…' : 'Closing…';

        return (
          <div className="conflict-banner" key={s.id}>
            {s.paused ? (
              <>
                <span>
                  ⏸️ <b>{s.name}</b> is paused.{' '}
                  {s.can_resume
                    ? 'It starts again when you restart your PC.'
                    : 'Open it again whenever you want it back.'}
                </span>
                {s.can_resume && (
                  <button className="btn-small" disabled={busyId !== null} onClick={() => onAction(s.id, 'resume')}>
                    {busy ? waitLabel : 'Resume'}
                  </button>
                )}
              </>
            ) : (
              <>
                <span>
                  ⚠️ <b>{s.name}</b> is running and may override your colors.
                  {s.needs_admin && ' Pausing it asks for admin permission.'}
                </span>
                <span className="conflict-actions">
                  <button className="btn-small" disabled={busyId !== null} onClick={() => onAction(s.id, 'pause')}>
                    {busy ? waitLabel : 'Pause it'}
                  </button>
                  <button className="btn-small btn-ghost" disabled={busyId !== null} onClick={() => onAction(s.id, 'ignore')}>
                    Ignore
                  </button>
                </span>
              </>
            )}
          </div>
        );
      })}
    </div>
  );
}

export default ConflictBanners;
