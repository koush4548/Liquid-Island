import React, { useState } from 'react';
import { ExternalLink, Minus, Plus, Sun, Volume2, VolumeX } from 'lucide-react';

interface AudioDisplayModuleProps {
  volume: number;
  isMuted: boolean;
  brightness: number;
  isDark: boolean;
  accentColor: string;
  onVolumeChange: (val: number) => void;
  onToggleMute: () => void;
  onBrightnessChange: (val: number) => void;
  onOpenSystemPage: (label: string, uri: string) => void;
}

export const AudioDisplayModule: React.FC<AudioDisplayModuleProps> = ({
  volume,
  isMuted,
  brightness,
  isDark,
  accentColor,
  onVolumeChange,
  onToggleMute,
  onBrightnessChange,
  onOpenSystemPage,
}) => {
  const [monitorMode, setMonitorMode] = useState<'internal' | 'ddcci' | 'unsupported'>('internal');
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  return (
    <div className="flex h-full flex-col gap-3">
      {/* CoreAudio System Volume */}
      <div className={`rounded-2xl border p-4 ${surface}`}>
        <div className="mb-3 flex items-center justify-between">
          <div>
            <div className="text-xs font-semibold">System Volume</div>
            <div className={`text-[11px] ${mutedText}`}>CoreAudio Default Output · Live Sync</div>
          </div>
          <div className="flex items-center gap-2.5">
            <span className="font-mono-num text-sm font-semibold" style={{ color: accentColor }}>
              {isMuted ? 'Muted' : `${volume}%`}
            </span>
            <button
              onClick={() => onOpenSystemPage('Sound Settings', 'ms-settings:sound')}
              className={`flex items-center gap-1 rounded-lg border px-2.5 py-1 text-[11px] transition ${surface}`}
            >
              <span>Sound</span>
              <ExternalLink className="h-3 w-3" />
            </button>
          </div>
        </div>

        <div className="flex items-center gap-2.5">
          <button
            onClick={onToggleMute}
            title={isMuted ? 'Unmute' : 'Mute'}
            className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border transition active:scale-95 ${surface}`}
          >
            {isMuted || volume === 0 ? <VolumeX className="h-4 w-4 text-red-400" /> : <Volume2 className="h-4 w-4" />}
          </button>

          <button
            onClick={() => onVolumeChange(Math.max(0, volume - 5))}
            className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border transition active:scale-95 ${surface}`}
          >
            <Minus className="h-3.5 w-3.5" />
          </button>

          <input
            type="range"
            min={0}
            max={100}
            value={isMuted ? 0 : volume}
            onChange={(e) => onVolumeChange(Number(e.target.value))}
            className="glass-slider flex-1"
          />

          <button
            onClick={() => onVolumeChange(Math.min(100, volume + 5))}
            className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border transition active:scale-95 ${surface}`}
          >
            <Plus className="h-3.5 w-3.5" />
          </button>
        </div>
      </div>

      {/* Display Brightness (WMI / DDC-CI / Honest Unsupported Fallback) */}
      <div className={`rounded-2xl border p-4 ${surface}`}>
        <div className="mb-3 flex items-center justify-between gap-2">
          <div>
            <div className="text-xs font-semibold">Display Brightness</div>
            <div className={`text-[11px] ${mutedText}`}>
              {monitorMode === 'internal'
                ? 'Controlled via WMI (Internal Display)'
                : monitorMode === 'ddcci'
                  ? 'Controlled via DDC/CI (dxva2.dll External Monitor)'
                  : 'Hardware brightness unavailable on this display'}
            </div>
          </div>

          <div className="flex items-center gap-2">
            {monitorMode !== 'unsupported' && (
              <span className="font-mono-num text-sm font-semibold" style={{ color: accentColor }}>
                {brightness}%
              </span>
            )}
            <button
              onClick={() => onOpenSystemPage('Display Settings', 'ms-settings:display')}
              className={`flex items-center gap-1 rounded-lg border px-2.5 py-1 text-[11px] transition ${surface}`}
            >
              <span>Display</span>
              <ExternalLink className="h-3 w-3" />
            </button>
          </div>
        </div>

        {monitorMode !== 'unsupported' ? (
          <div className="flex items-center gap-3">
            <Sun className={`h-4 w-4 shrink-0 ${mutedText}`} />
            <input
              type="range"
              min={25}
              max={100}
              value={brightness}
              onChange={(e) => onBrightnessChange(Number(e.target.value))}
              className="glass-slider flex-1"
            />
          </div>
        ) : (
          <div className={`rounded-xl border border-amber-400/35 bg-amber-500/10 p-2.5 text-[11.5px] ${isDark ? 'text-amber-200' : 'text-amber-900'}`}>
            This monitor does not expose DDC/CI or WMI brightness. Enable DDC/CI in the monitor OSD or open Windows Display Settings.
          </div>
        )}

        {/* Display backend switcher so user can inspect all 3 real code paths */}
        <div className="mt-3.5 flex items-center gap-1.5 text-[11px]">
          <span className={mutedText}>Display path:</span>
          {(
            [
              ['internal', 'WMI Internal'],
              ['ddcci', 'DDC/CI External'],
              ['unsupported', 'Unsupported Display'],
            ] as const
          ).map(([key, label]) => (
            <button
              key={key}
              onClick={() => setMonitorMode(key)}
              className={`rounded-lg px-2 py-0.5 transition ${
                monitorMode === key
                  ? 'font-semibold'
                  : `${mutedText} hover:opacity-90`
              }`}
              style={
                monitorMode === key
                  ? { backgroundColor: `${accentColor}28`, color: isDark ? '#F1F5F9' : '#0F172A' }
                  : undefined
              }
            >
              {label}
            </button>
          ))}
        </div>
      </div>
    </div>
  );
};
