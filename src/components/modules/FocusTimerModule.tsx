import React from 'react';
import { Pause, Play, RotateCcw, SkipForward, Volume2 } from 'lucide-react';

export type FocusPhase = 'idle' | 'work' | 'shortBreak' | 'longBreak';

interface FocusTimerModuleProps {
  phase: FocusPhase;
  remainingSec: number;
  totalSec: number;
  isRunning: boolean;
  completedSessions: number;
  workMin: number;
  shortBreakMin: number;
  longBreakMin: number;
  playSound: boolean;
  isDark: boolean;
  accentColor: string;
  onToggleRun: () => void;
  onReset: () => void;
  onSkip: () => void;
  onUpdateConfig: (work: number, shortB: number, longB: number, sound: boolean) => void;
}

export const FocusTimerModule: React.FC<FocusTimerModuleProps> = ({
  phase,
  remainingSec,
  totalSec,
  isRunning,
  completedSessions,
  workMin,
  shortBreakMin,
  longBreakMin,
  playSound,
  isDark,
  accentColor,
  onToggleRun,
  onReset,
  onSkip,
  onUpdateConfig,
}) => {
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const inputSurface = isDark
    ? 'bg-white/[0.07] border-white/[0.14] text-slate-100'
    : 'bg-white/70 border-slate-900/[0.12] text-slate-900';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const mins = Math.floor(remainingSec / 60).toString().padStart(2, '0');
  const secs = (remainingSec % 60).toString().padStart(2, '0');
  const pct = totalSec > 0 ? Math.min(100, Math.max(0, ((totalSec - remainingSec) / totalSec) * 100)) : 0;

  const phaseLabel =
    phase === 'work'
      ? 'Focus Session'
      : phase === 'shortBreak'
        ? 'Short Break'
        : phase === 'longBreak'
          ? 'Long Break'
          : 'Ready to Focus';

  return (
    <div className="flex h-full flex-col justify-between gap-3">
      {/* Main Timer Display */}
      <div className={`flex flex-col items-center rounded-2xl border px-4 py-4 ${surface}`}>
        <div className="text-xs font-semibold" style={{ color: accentColor }}>
          {phaseLabel}
        </div>
        <div className="font-mono-num my-1 text-4xl font-semibold tracking-tight">
          {mins}:{secs}
        </div>

        <div className={`mt-1.5 h-1.5 w-64 overflow-hidden rounded-full ${isDark ? 'bg-white/10' : 'bg-slate-900/10'}`}>
          <div
            className="h-full rounded-full transition-all duration-300"
            style={{ width: `${pct}%`, backgroundColor: accentColor }}
          />
        </div>

        <div className="mt-4 flex items-center gap-2">
          <button
            onClick={onToggleRun}
            className="flex items-center gap-1.5 rounded-xl border px-4 py-1.5 text-xs font-semibold transition active:scale-95"
            style={{ backgroundColor: `${accentColor}30`, borderColor: `${accentColor}99` }}
          >
            {isRunning ? <Pause className="h-3.5 w-3.5" /> : <Play className="h-3.5 w-3.5" />}
            <span>{isRunning ? 'Pause' : phase === 'idle' ? 'Start Focus' : 'Resume'}</span>
          </button>
          <button
            onClick={onReset}
            className={`flex items-center gap-1 rounded-xl border px-3 py-1.5 text-xs transition active:scale-95 ${surface}`}
          >
            <RotateCcw className="h-3.5 w-3.5" /> Reset
          </button>
          <button
            onClick={onSkip}
            className={`flex items-center gap-1 rounded-xl border px-3 py-1.5 text-xs transition active:scale-95 ${surface}`}
          >
            <SkipForward className="h-3.5 w-3.5" /> Skip
          </button>
        </div>

        <div className={`font-mono-num mt-2.5 text-[11px] ${mutedText}`}>
          Completed work sessions: {completedSessions}
        </div>
      </div>

      {/* Presets & Custom Durations */}
      <div className={`rounded-2xl border p-3 ${surface}`}>
        <div className="mb-2.5 flex items-center justify-between">
          <span className={`text-xs ${mutedText}`}>Presets</span>
          <div className="flex items-center gap-1.5">
            {[
              { label: '25 / 5', w: 25, s: 5, l: 15 },
              { label: '50 / 10', w: 50, s: 10, l: 20 },
              { label: '1 / 1 (Demo)', w: 1, s: 1, l: 2 },
            ].map((p) => (
              <button
                key={p.label}
                onClick={() => onUpdateConfig(p.w, p.s, p.l, playSound)}
                className={`rounded-lg border px-2.5 py-1 text-[11px] whitespace-nowrap transition ${surface}`}
              >
                {p.label}
              </button>
            ))}
          </div>
        </div>

        <div className="grid grid-cols-3 gap-2">
          <div>
            <label className={`mb-1 block text-[10.5px] ${mutedText}`}>Work (min)</label>
            <input
              type="number"
              min={1}
              max={180}
              value={workMin}
              onChange={(e) => onUpdateConfig(Math.max(1, Number(e.target.value) || 1), shortBreakMin, longBreakMin, playSound)}
              className={`font-mono-num w-full rounded-lg border px-2 py-1 text-xs ${inputSurface}`}
            />
          </div>
          <div>
            <label className={`mb-1 block text-[10.5px] ${mutedText}`}>Short Break</label>
            <input
              type="number"
              min={1}
              max={60}
              value={shortBreakMin}
              onChange={(e) => onUpdateConfig(workMin, Math.max(1, Number(e.target.value) || 1), longBreakMin, playSound)}
              className={`font-mono-num w-full rounded-lg border px-2 py-1 text-xs ${inputSurface}`}
            />
          </div>
          <div>
            <label className={`mb-1 block text-[10.5px] ${mutedText}`}>Long Break</label>
            <input
              type="number"
              min={1}
              max={90}
              value={longBreakMin}
              onChange={(e) => onUpdateConfig(workMin, shortBreakMin, Math.max(1, Number(e.target.value) || 1), playSound)}
              className={`font-mono-num w-full rounded-lg border px-2 py-1 text-xs ${inputSurface}`}
            />
          </div>
        </div>

        <label className="mt-2.5 flex items-center gap-2 text-xs">
          <input
            type="checkbox"
            checked={playSound}
            onChange={(e) => onUpdateConfig(workMin, shortBreakMin, longBreakMin, e.target.checked)}
          />
          <Volume2 className={`h-3.5 w-3.5 ${mutedText}`} />
          <span>Play glass completion chime</span>
        </label>
      </div>
    </div>
  );
};
