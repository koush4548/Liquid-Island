import React from 'react';
import { Download, RotateCcw } from 'lucide-react';
import { AnimationQuality, IslandSettings, ModuleId, ThemePreference } from '../../types/island';
import { downloadNativeWindowsSolutionZip, getNativeFileCount } from '../../utils/zipExport';

const ACCENT_PRESETS = ['#7AB8FF', '#9AD8FF', '#A5B4FC', '#6EE7B7', '#FCD34D', '#FDA4AF', '#E2E8F0'];

const MODULE_LABELS: Array<[Exclude<ModuleId, 'settings'>, string]> = [
  ['launcher', 'Launcher'],
  ['media', 'Media'],
  ['audio', 'Audio / Display'],
  ['notifications', 'Notifications'],
  ['monitor', 'System Monitor'],
  ['focus', 'Focus Timer'],
  ['clipboard', 'Clipboard'],
  ['notes', 'Quick Notes'],
  ['quick', 'Quick Settings'],
];

interface SettingsModuleProps {
  settings: IslandSettings;
  isDark: boolean;
  onPatch: (patch: Partial<IslandSettings>) => void;
  onReset: () => void;
}

export const SettingsModule: React.FC<SettingsModuleProps> = ({
  settings,
  isDark,
  onPatch,
  onReset,
}) => {
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const toggleModule = (id: Exclude<ModuleId, 'settings'>) => {
    onPatch({
      enabledModules: {
        ...settings.enabledModules,
        [id]: !settings.enabledModules[id],
      },
    });
  };

  return (
    <div className="glass-scroll h-full space-y-3 overflow-y-auto pr-1 text-xs">
      {/* Appearance */}
      <section className={`space-y-2.5 rounded-2xl border p-3.5 ${surface}`}>
        <div className="flex items-center justify-between">
          <span className="font-semibold" style={{ color: settings.accentColor }}>
            Appearance (Liquid Glass)
          </span>
          <div className="flex items-center gap-1 rounded-lg bg-black/15 p-0.5">
            {(['dark', 'light', 'auto'] as ThemePreference[]).map((t) => (
              <button
                key={t}
                onClick={() => onPatch({ theme: t })}
                className={`rounded-md px-2.5 py-0.5 text-[11px] capitalize transition ${
                  settings.theme === t ? 'bg-white/20 font-semibold' : mutedText
                }`}
              >
                {t}
              </button>
            ))}
          </div>
        </div>

        <div className="flex items-center justify-between">
          <span className={mutedText}>Accent Reflection Tint</span>
          <div className="flex items-center gap-1.5">
            {ACCENT_PRESETS.map((hex) => (
              <button
                key={hex}
                onClick={() => onPatch({ accentColor: hex })}
                title={hex}
                className="h-5 w-5 rounded-full border transition hover:scale-110"
                style={{
                  backgroundColor: hex,
                  borderColor: settings.accentColor === hex ? '#FFFFFF' : 'rgba(255,255,255,0.2)',
                  transform: settings.accentColor === hex ? 'scale(1.15)' : undefined,
                }}
              />
            ))}
          </div>
        </div>

        <div className="grid grid-cols-2 gap-x-4 gap-y-2 pt-0.5">
          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Glass Opacity</span>
              <span className="font-mono-num">{Math.round(settings.glassOpacity * 100)}%</span>
            </div>
            <input
              type="range"
              min={0.35}
              max={0.96}
              step={0.02}
              value={settings.glassOpacity}
              onChange={(e) => onPatch({ glassOpacity: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Backdrop Blur</span>
              <span className="font-mono-num">{Math.round(settings.blurIntensity * 100)}%</span>
            </div>
            <input
              type="range"
              min={0}
              max={1}
              step={0.05}
              value={settings.blurIntensity}
              onChange={(e) => onPatch({ blurIntensity: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Reflections</span>
              <span className="font-mono-num">{Math.round(settings.reflectionIntensity * 100)}%</span>
            </div>
            <input
              type="range"
              min={0}
              max={1}
              step={0.05}
              value={settings.reflectionIntensity}
              onChange={(e) => onPatch({ reflectionIntensity: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Edge Refraction</span>
              <span className="font-mono-num">{Math.round(settings.refractionStrength * 100)}%</span>
            </div>
            <input
              type="range"
              min={0}
              max={1}
              step={0.05}
              value={settings.refractionStrength}
              onChange={(e) => onPatch({ refractionStrength: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Corner Radius</span>
              <span className="font-mono-num">{settings.expandedCornerRadius}px</span>
            </div>
            <input
              type="range"
              min={14}
              max={38}
              value={settings.expandedCornerRadius}
              onChange={(e) => onPatch({ expandedCornerRadius: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Spring Intensity</span>
              <span className="font-mono-num">{Math.round(settings.animationIntensity * 100)}%</span>
            </div>
            <input
              type="range"
              min={0}
              max={1.4}
              step={0.1}
              value={settings.animationIntensity}
              onChange={(e) => onPatch({ animationIntensity: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>
        </div>
      </section>

      {/* Window Behaviour & Positioning */}
      <section className={`space-y-2.5 rounded-2xl border p-3.5 ${surface}`}>
        <div className="font-semibold" style={{ color: settings.accentColor }}>
          Window &amp; Behaviour
        </div>

        <div className="grid grid-cols-2 gap-4">
          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Horizontal Offset X</span>
              <span className="font-mono-num">{settings.offsetX}px</span>
            </div>
            <input
              type="range"
              min={-260}
              max={260}
              value={settings.offsetX}
              onChange={(e) => onPatch({ offsetX: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Top Offset Y (Tab Safe)</span>
              <span className="font-mono-num">{settings.offsetY}px</span>
            </div>
            <input
              type="range"
              min={0}
              max={64}
              value={settings.offsetY}
              onChange={(e) => onPatch({ offsetY: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>
        </div>

        <div className="grid grid-cols-2 gap-2 pt-1">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.autoCollapseOutside}
              onChange={(e) => onPatch({ autoCollapseOutside: e.target.checked })}
            />
            <span>Click outside to collapse</span>
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.autoHideOnMaximized}
              onChange={(e) => onPatch({ autoHideOnMaximized: e.target.checked })}
            />
            <span>Auto-hide on maximized window</span>
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.hoverPeek}
              onChange={(e) => onPatch({ hoverPeek: e.target.checked })}
            />
            <span>Liquid hover peek</span>
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.startWithWindows}
              onChange={(e) => onPatch({ startWithWindows: e.target.checked })}
            />
            <span>Start with Windows (HKCU)</span>
          </label>
        </div>
      </section>

      {/* Compact Widgets & Modules */}
      <section className={`space-y-2.5 rounded-2xl border p-3.5 ${surface}`}>
        <div className="flex items-center justify-between">
          <span className="font-semibold" style={{ color: settings.accentColor }}>
            Compact Widgets &amp; Modules
          </span>
          <div className="flex items-center gap-2">
            <span className={mutedText}>Max compact slots</span>
            <span className="font-mono-num font-semibold">{settings.maxCompactWidgets}</span>
            <input
              type="range"
              min={1}
              max={5}
              value={settings.maxCompactWidgets}
              onChange={(e) => onPatch({ maxCompactWidgets: Number(e.target.value) })}
              className="glass-slider w-20"
            />
          </div>
        </div>

        <div className="grid grid-cols-3 gap-1.5">
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactClock}
              onChange={(e) => onPatch({ showCompactClock: e.target.checked })}
            />
            <span>Clock</span>
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactBattery}
              onChange={(e) => onPatch({ showCompactBattery: e.target.checked })}
            />
            <span>Battery</span>
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactMedia}
              onChange={(e) => onPatch({ showCompactMedia: e.target.checked })}
            />
            <span>Media Thumb</span>
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactNotificationDot}
              onChange={(e) => onPatch({ showCompactNotificationDot: e.target.checked })}
            />
            <span>Alert Dot</span>
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactFocusTimer}
              onChange={(e) => onPatch({ showCompactFocusTimer: e.target.checked })}
            />
            <span>Focus Timer</span>
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="checkbox"
              checked={settings.showCompactTelemetry}
              onChange={(e) => onPatch({ showCompactTelemetry: e.target.checked })}
            />
            <span>CPU / GPU</span>
          </label>
        </div>

        <div className={`border-t pt-2 ${isDark ? 'border-white/10' : 'border-slate-900/10'}`}>
          <div className={`mb-1.5 text-[11px] ${mutedText}`}>Enabled Expanded Tabs</div>
          <div className="grid grid-cols-3 gap-1.5">
            {MODULE_LABELS.map(([id, label]) => (
              <label key={id} className="flex items-center gap-1.5">
                <input
                  type="checkbox"
                  checked={settings.enabledModules[id]}
                  onChange={() => toggleModule(id)}
                />
                <span>{label}</span>
              </label>
            ))}
          </div>
        </div>
      </section>

      {/* Now-Playing Media Artwork */}
      <section className={`space-y-2.5 rounded-2xl border p-3.5 ${surface}`}>
        <div className="font-semibold" style={{ color: settings.accentColor }}>
          Now-Playing Media Artwork
        </div>

        <div className="grid grid-cols-1 gap-1.5">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.showArtworkInCompact}
              onChange={(e) => onPatch({ showArtworkInCompact: e.target.checked })}
            />
            <span>Show artwork thumbnail in compact island</span>
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.showArtworkGlow}
              onChange={(e) => onPatch({ showArtworkGlow: e.target.checked })}
            />
            <span>Ambient dominant-color glow behind media player</span>
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={settings.preferVideoThumbnails}
              onChange={(e) => onPatch({ preferVideoThumbnails: e.target.checked })}
            />
            <span>Prefer video &amp; browser thumbnails over fallback</span>
          </label>
        </div>

        <div className="grid grid-cols-2 gap-4 pt-0.5">
          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>Artwork Corner Radius</span>
              <span className="font-mono-num">{settings.artworkCornerRadius}px</span>
            </div>
            <input
              type="range"
              min={4}
              max={28}
              value={settings.artworkCornerRadius}
              onChange={(e) => onPatch({ artworkCornerRadius: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>

          <label className="space-y-1">
            <div className="flex justify-between">
              <span className={mutedText}>LRU Cache Size</span>
              <span className="font-mono-num">{settings.artworkCacheSize} items</span>
            </div>
            <input
              type="range"
              min={5}
              max={60}
              step={5}
              value={settings.artworkCacheSize}
              onChange={(e) => onPatch({ artworkCacheSize: Number(e.target.value) })}
              className="glass-slider w-full"
            />
          </label>
        </div>
      </section>

      {/* Performance, Privacy & Native Win11 Export */}
      <section className={`space-y-2.5 rounded-2xl border p-3.5 ${surface}`}>
        <div className="flex items-center justify-between">
          <span className="font-semibold" style={{ color: settings.accentColor }}>
            Performance &amp; Native Package
          </span>
          <select
            value={settings.animationQuality}
            onChange={(e) => onPatch({ animationQuality: e.target.value as AnimationQuality })}
            className={`rounded-lg border px-2 py-1 text-[11px] ${
              isDark ? 'border-white/15 bg-white/10 text-slate-100' : 'border-slate-900/10 bg-white text-slate-900'
            }`}
          >
            <option value="high" className="bg-slate-900 text-slate-100">Animation: High</option>
            <option value="balanced" className="bg-slate-900 text-slate-100">Animation: Balanced</option>
            <option value="reduced" className="bg-slate-900 text-slate-100">Animation: Reduced</option>
          </select>
        </div>

        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            checked={settings.resourceSavingMode}
            onChange={(e) => onPatch({ resourceSavingMode: e.target.checked })}
          />
          <span>Resource-Saving Mode (pauses glass refraction/shaders &amp; lowers polling)</span>
        </label>

        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            checked={settings.ignoreSensitiveClipboard}
            onChange={(e) => onPatch({ ignoreSensitiveClipboard: e.target.checked })}
          />
          <span>Ignore sensitive clipboard content (API keys, JWTs, cards, passwords)</span>
        </label>

        <div className="flex items-center justify-between pt-1">
          <button
            onClick={downloadNativeWindowsSolutionZip}
            className="flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-[11.5px] font-medium transition active:scale-95"
            style={{ backgroundColor: `${settings.accentColor}26`, borderColor: `${settings.accentColor}88` }}
          >
            <Download className="h-3.5 w-3.5" />
            <span>Export Native Win11 WPF Solution ({getNativeFileCount()} files)</span>
          </button>

          <button
            onClick={onReset}
            className={`flex items-center gap-1 rounded-xl border px-3 py-1.5 text-[11.5px] transition ${surface}`}
          >
            <RotateCcw className="h-3.5 w-3.5" /> Reset Defaults
          </button>
        </div>
      </section>
    </div>
  );
};
