import React, { useState } from 'react';
import {
  Activity,
  Bluetooth,
  Calculator,
  Calendar,
  Folder,
  Link2,
  Monitor,
  Plus,
  Scissors,
  Settings,
  Volume2,
  Wifi,
} from 'lucide-react';
import { QuickShortcut } from '../../types/island';

const ICON_MAP: Record<string, React.ComponentType<{ className?: string; style?: React.CSSProperties }>> = {
  wifi: Wifi,
  bluetooth: Bluetooth,
  sound: Volume2,
  display: Monitor,
  settings: Settings,
  explorer: Folder,
  taskmgr: Activity,
  calc: Calculator,
  calendar: Calendar,
  snip: Scissors,
  custom: Link2,
};

interface QuickSettingsModuleProps {
  shortcuts: QuickShortcut[];
  isDark: boolean;
  accentColor: string;
  onExecute: (shortcut: QuickShortcut) => void;
  onAddCustom: (label: string, uri: string) => void;
  onRemoveCustom: (id: string) => void;
}

export const QuickSettingsModule: React.FC<QuickSettingsModuleProps> = ({
  shortcuts,
  isDark,
  accentColor,
  onExecute,
  onAddCustom,
  onRemoveCustom,
}) => {
  const [adding, setAdding] = useState(false);
  const [label, setLabel] = useState('');
  const [uri, setUri] = useState('ms-settings:');
  const [errorMessage, setErrorMessage] = useState('');

  const tileSurface = isDark
    ? 'bg-white/[0.06] border-white/[0.11] hover:bg-white/[0.12] hover:border-white/[0.24]'
    : 'bg-white/60 border-slate-900/[0.09] hover:bg-white/85 hover:border-slate-900/[0.2]';
  const iconButtonSurface = isDark
    ? 'border-white/12 bg-white/[0.06] hover:bg-white/[0.14]'
    : 'border-slate-900/10 bg-white/65 hover:bg-white';
  const inputSurface = isDark
    ? 'bg-white/[0.07] border-white/[0.14] text-slate-100 placeholder-slate-400'
    : 'bg-white/75 border-slate-900/[0.12] text-slate-900 placeholder-slate-500';

  const handleSaveCustom = () => {
    const cleanLabel = label.trim();
    const cleanUri = uri.trim();
    if (!cleanLabel || !cleanUri) {
      setErrorMessage('Enter both a short name and an ms-settings: URI or executable.');
      return;
    }
    onAddCustom(cleanLabel, cleanUri);
    setLabel('');
    setUri('ms-settings:');
    setAdding(false);
    setErrorMessage('');
  };

  const handleTileClick = (item: QuickShortcut) => {
    if (!item.uri.trim()) {
      setErrorMessage(`Couldn't open ${item.label}: target URI is empty.`);
      return;
    }
    setErrorMessage('');
    onExecute(item);
  };

  return (
    <div className="flex h-full flex-col gap-2 overflow-hidden">
      {/* Minimal Header with small Custom URI icon button */}
      <div className="flex items-center justify-between px-0.5">
        <span className="text-xs font-semibold">Quick</span>
        <button
          onClick={() => {
            setErrorMessage('');
            setAdding((v) => !v);
          }}
          title="Add custom Windows URI or utility shortcut"
          aria-label="Add custom shortcut"
          className={`flex h-6 w-6 items-center justify-center rounded-lg border transition active:scale-95 ${iconButtonSurface}`}
        >
          <Plus className="h-3.5 w-3.5" />
        </button>
      </div>

      {/* Inline Custom URI Input Bar (collapsed by default) */}
      {adding && (
        <div className={`flex items-center gap-1.5 rounded-xl border p-2 ${tileSurface}`}>
          <input
            value={label}
            onChange={(e) => setLabel(e.target.value)}
            placeholder="Name (e.g., Updates)"
            className={`w-36 rounded-lg border px-2 py-1 text-xs focus:outline-none ${inputSurface}`}
          />
          <input
            value={uri}
            onChange={(e) => setUri(e.target.value)}
            placeholder="ms-settings: URI or tool"
            className={`font-mono-num flex-1 rounded-lg border px-2 py-1 text-[11px] focus:outline-none ${inputSurface}`}
          />
          <button
            onClick={handleSaveCustom}
            className="rounded-lg border px-2.5 py-1 text-xs font-semibold transition active:scale-95"
            style={{ backgroundColor: `${accentColor}30`, borderColor: `${accentColor}90` }}
          >
            Add
          </button>
        </div>
      )}

      {/* Inline Error Banner (rendered ONLY on failure) */}
      {errorMessage && (
        <div className="truncate rounded-xl border border-red-400/50 bg-red-500/15 px-2.5 py-1.5 text-[11px] text-red-300">
          {errorMessage}
        </div>
      )}

      {/* Uniform 4-Column Square-ish Glass Tile Grid */}
      <div className="glass-scroll grid min-h-0 flex-1 auto-rows-[74px] grid-cols-4 gap-2 overflow-y-auto overflow-x-hidden p-0.5">
        {shortcuts.map((item) => {
          const Icon = ICON_MAP[item.iconKey] ?? Link2;
          return (
            <button
              key={item.id}
              type="button"
              title={item.isCustom ? `${item.description} (Right-click to remove)` : item.description}
              onClick={() => handleTileClick(item)}
              onContextMenu={(e) => {
                if (item.isCustom) {
                  e.preventDefault();
                  onRemoveCustom(item.id);
                }
              }}
              className={`flex h-[74px] flex-col items-center justify-center gap-1.5 overflow-hidden rounded-2xl border px-2 transition duration-150 hover:scale-[1.03] active:scale-[0.96] ${tileSurface}`}
            >
              <Icon className="h-6 w-6 shrink-0" style={{ color: accentColor }} />
              <span className="w-full truncate text-center text-[11.5px] font-medium leading-tight">
                {item.label}
              </span>
            </button>
          );
        })}
      </div>
    </div>
  );
};
