import React, { useState } from 'react';
import {
  BatteryCharging,
  BatteryLow,
  BellRing,
  Eye,
  EyeOff,
  Globe,
  Maximize2,
  Settings,
  SlidersHorizontal,
  Volume1,
  Volume2,
  VolumeX,
  X,
  Zap,
} from 'lucide-react';
import { AnimatePresence, motion } from 'motion/react';

export interface DesktopWindowItem {
  id: string;
  title: string;
  subtitle: string;
  uriOrPath: string;
  accent: string;
}

interface DesktopEnvironmentProps {
  isDark: boolean;
  brightness: number;
  volume: number;
  isMuted: boolean;
  batteryPercent: number;
  isCharging: boolean;
  timeText: string;
  dateText: string;
  accentColor: string;
  isIslandHidden: boolean;
  maximizedBrowserOpen: boolean;
  openWindows: DesktopWindowItem[];
  onDesktopBackgroundClick: () => void;
  onToggleIslandExpand: () => void;
  onToggleIslandHidden: () => void;
  onOpenIslandSettings: () => void;
  onToggleMaximizedBrowser: () => void;
  onCloseWindow: (id: string) => void;
  onSimulateVolumeStep: (delta: number) => void;
  onSimulateChargerToggle: () => void;
  onSimulateLowBattery: () => void;
  onSimulateWindowsNotification: () => void;
}

const DARK_WALLPAPER = '/src/assets/images/wallpaper_dark_glass_1796480306412.jpg';
const LIGHT_WALLPAPER = '/src/assets/images/wallpaper_light_glass_1796480306333.jpg';

export const DesktopEnvironment: React.FC<DesktopEnvironmentProps> = ({
  isDark,
  brightness,
  volume,
  isMuted,
  batteryPercent,
  isCharging,
  timeText,
  dateText,
  accentColor,
  isIslandHidden,
  maximizedBrowserOpen,
  openWindows,
  onDesktopBackgroundClick,
  onToggleIslandExpand,
  onToggleIslandHidden,
  onOpenIslandSettings,
  onToggleMaximizedBrowser,
  onCloseWindow,
  onSimulateVolumeStep,
  onSimulateChargerToggle,
  onSimulateLowBattery,
  onSimulateWindowsNotification,
}) => {
  const [trayMenuOpen, setTrayMenuOpen] = useState(false);
  const [simMenuOpen, setSimMenuOpen] = useState(false);

  const taskbarSurface = isDark
    ? 'bg-slate-950/65 border-white/[0.09] text-slate-100'
    : 'bg-white/65 border-slate-900/[0.08] text-slate-900';
  const menuSurface = isDark
    ? 'bg-slate-900/90 border-white/15 text-slate-100'
    : 'bg-white/92 border-slate-900/12 text-slate-900';

  return (
    <div
      className="fixed inset-0 overflow-hidden"
      style={{ filter: `brightness(${Math.max(0.35, brightness / 100)})` }}
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) {
          setTrayMenuOpen(false);
          setSimMenuOpen(false);
          onDesktopBackgroundClick();
        }
      }}
    >
      {/* Bespoke High-Resolution Glass Wallpaper */}
      <img
        src={isDark ? DARK_WALLPAPER : LIGHT_WALLPAPER}
        alt="Windows 11 architectural glass wallpaper"
        referrerPolicy="no-referrer"
        onMouseDown={() => {
          setTrayMenuOpen(false);
          setSimMenuOpen(false);
          onDesktopBackgroundClick();
        }}
        className="h-full w-full object-cover transition-opacity duration-500"
      />

      {/* Optional Maximized Browser Window to test non-overlap & auto-hide */}
      <AnimatePresence>
        {maximizedBrowserOpen && (
          <motion.div
            initial={{ opacity: 0, scale: 0.985 }}
            animate={{ opacity: 1, scale: 1 }}
            exit={{ opacity: 0, scale: 0.985 }}
            transition={{ duration: 0.18 }}
            onMouseDown={(e) => {
              e.stopPropagation();
              onDesktopBackgroundClick();
            }}
            className={`fixed inset-x-0 top-0 bottom-12 z-10 flex flex-col border-b ${
              isDark ? 'border-white/10 bg-slate-950/88 text-slate-100' : 'border-slate-900/10 bg-white/92 text-slate-900'
            } backdrop-blur-xl`}
          >
            {/* Browser Tab Bar (showing tabs on left and window close buttons on right) */}
            <div
              className={`flex h-10 items-center justify-between border-b px-3 ${
                isDark ? 'border-white/10 bg-slate-900/90' : 'border-slate-900/10 bg-slate-100/90'
              }`}
            >
              <div className="flex items-center gap-2">
                <div
                  className={`flex items-center gap-2 rounded-t-lg px-3 py-1.5 text-xs font-medium ${
                    isDark ? 'bg-slate-800 text-slate-100' : 'bg-white text-slate-900'
                  }`}
                >
                  <Globe className="h-3.5 w-3.5 text-sky-400" />
                  <span>Documentation — Browser Tab</span>
                </div>
                <div className="px-2 text-xs opacity-60">Release Notes</div>
              </div>

              <button
                onClick={onToggleMaximizedBrowser}
                title="Close browser window"
                className="flex h-7 w-9 items-center justify-center rounded-md transition hover:bg-red-500/80 hover:text-white"
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            <div className="flex flex-1 flex-col items-center justify-center px-6 text-center">
              <div className="max-w-md space-y-2">
                <div className="text-base font-semibold">Maximized Window Overlap Check</div>
                <p className="text-xs leading-relaxed opacity-70">
                  Notice that browser tabs on the top-left and window close buttons on the top-right remain completely accessible.
                  Enable <strong>Auto-hide on maximized window</strong> or adjust <strong>Top Offset Y</strong> in Settings to test both behaviours.
                </p>
              </div>
            </div>
          </motion.div>
        )}
      </AnimatePresence>

      {/* Launched Apps / Opened Windows Settings Pages */}
      <AnimatePresence>
        {openWindows.map((win, idx) => (
          <motion.div
            key={win.id}
            initial={{ opacity: 0, y: 18, scale: 0.96 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 10, scale: 0.96 }}
            transition={{ type: 'spring', stiffness: 420, damping: 30 }}
            style={{ bottom: 68 + idx * 26, left: 28 + idx * 24 }}
            onMouseDown={(e) => e.stopPropagation()}
            className={`fixed z-20 w-88 overflow-hidden rounded-2xl border shadow-2xl backdrop-blur-2xl ${
              isDark ? 'border-white/15 bg-slate-900/82 text-slate-100' : 'border-slate-900/12 bg-white/86 text-slate-900'
            }`}
          >
            <div
              className={`flex items-center justify-between border-b px-4 py-2.5 ${
                isDark ? 'border-white/10' : 'border-slate-900/10'
              }`}
            >
              <div className="flex items-center gap-2.5">
                <span className="h-2.5 w-2.5 rounded-full" style={{ backgroundColor: win.accent }} />
                <span className="text-xs font-semibold">{win.title}</span>
              </div>
              <button
                onClick={() => onCloseWindow(win.id)}
                className="rounded-lg p-1 opacity-75 transition hover:bg-white/15 hover:opacity-100"
              >
                <X className="h-3.5 w-3.5" />
              </button>
            </div>
            <div className="space-y-1.5 p-4 text-xs">
              <div className="font-medium">{win.subtitle}</div>
              <div className="font-mono-num truncate text-[11px] opacity-65">{win.uriOrPath}</div>
            </div>
          </motion.div>
        ))}
      </AnimatePresence>

      {/* Windows 11 Frosted Taskbar */}
      <div
        onMouseDown={(e) => e.stopPropagation()}
        className={`fixed inset-x-0 bottom-0 z-30 flex h-12 items-center justify-between border-t px-4 backdrop-blur-2xl ${taskbarSurface}`}
      >
        {/* Left: OS Event Simulator Drawer Trigger */}
        <div className="relative flex items-center gap-2">
          <button
            onClick={() => {
              setTrayMenuOpen(false);
              setSimMenuOpen((v) => !v);
            }}
            className={`flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-xs font-medium whitespace-nowrap transition ${
              isDark
                ? 'border-white/12 bg-white/[0.07] hover:bg-white/[0.14]'
                : 'border-slate-900/10 bg-white/75 hover:bg-white'
            }`}
          >
            <SlidersHorizontal className="h-3.5 w-3.5" style={{ color: accentColor }} />
            <span>Test OS Events</span>
          </button>

          <AnimatePresence>
            {simMenuOpen && (
              <motion.div
                initial={{ opacity: 0, y: 8 }}
                animate={{ opacity: 1, y: 0 }}
                exit={{ opacity: 0, y: 8 }}
                transition={{ duration: 0.14 }}
                className={`absolute bottom-12 left-0 w-64 space-y-1 rounded-2xl border p-2 shadow-2xl backdrop-blur-2xl ${menuSurface}`}
              >
                <div className="px-2 py-1 text-[11px] font-semibold opacity-70">
                  Trigger Live Island Event Peeks
                </div>
                <div className="grid grid-cols-2 gap-1">
                  <button
                    onClick={() => onSimulateVolumeStep(-10)}
                    className="flex items-center gap-1.5 rounded-xl px-2.5 py-1.5 text-xs hover:bg-white/10"
                  >
                    <Volume1 className="h-3.5 w-3.5" /> Vol −10%
                  </button>
                  <button
                    onClick={() => onSimulateVolumeStep(10)}
                    className="flex items-center gap-1.5 rounded-xl px-2.5 py-1.5 text-xs hover:bg-white/10"
                  >
                    <Volume2 className="h-3.5 w-3.5" /> Vol +10%
                  </button>
                </div>
                <button
                  onClick={onSimulateChargerToggle}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <BatteryCharging className="h-3.5 w-3.5 text-emerald-400" />
                  <span>{isCharging ? 'Unplug Charger' : 'Connect Charger'}</span>
                </button>
                <button
                  onClick={onSimulateLowBattery}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <BatteryLow className="h-3.5 w-3.5 text-red-400" />
                  <span>Simulate Low Battery (12%)</span>
                </button>
                <button
                  onClick={onSimulateWindowsNotification}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <BellRing className="h-3.5 w-3.5 text-sky-400" />
                  <span>Send Windows Notification</span>
                </button>
                <button
                  onClick={() => {
                    onToggleMaximizedBrowser();
                    setSimMenuOpen(false);
                  }}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <Maximize2 className="h-3.5 w-3.5 opacity-80" />
                  <span>{maximizedBrowserOpen ? 'Close Maximized Browser' : 'Open Maximized Browser'}</span>
                </button>
              </motion.div>
            )}
          </AnimatePresence>
        </div>

        {/* Center: Clean Windows 11 App Bar (Notice Liquid Island has NO taskbar entry!) */}
        <div className="flex items-center gap-2">
          <button
            onClick={onToggleMaximizedBrowser}
            title="Toggle Maximized Browser Window"
            className={`flex h-9 w-9 items-center justify-center rounded-lg transition ${
              maximizedBrowserOpen
                ? isDark
                  ? 'bg-white/15'
                  : 'bg-slate-900/10'
                : 'hover:bg-white/10'
            }`}
          >
            <Globe className="h-4.5 w-4.5 text-sky-400" />
          </button>

          {openWindows.map((w) => (
            <button
              key={w.id}
              onClick={() => onCloseWindow(w.id)}
              title={`${w.title} (click to close)`}
              className={`flex h-9 items-center gap-1.5 rounded-lg px-2.5 text-xs font-medium ${
                isDark ? 'bg-white/10 hover:bg-white/15' : 'bg-slate-900/8 hover:bg-slate-900/14'
              }`}
            >
              <span className="h-2 w-2 rounded-full" style={{ backgroundColor: w.accent }} />
              <span className="max-w-28 truncate">{w.title}</span>
            </button>
          ))}
        </div>

        {/* Right: System Tray (with Liquid Island Tray Icon + Menu) */}
        <div className="relative flex items-center gap-3 text-xs">
          {/* Liquid Island Tray Icon */}
          <button
            onClick={() => {
              setSimMenuOpen(false);
              setTrayMenuOpen((v) => !v);
            }}
            title="Liquid Island Tray Menu"
            className={`flex h-8 items-center gap-1.5 rounded-lg border px-2 transition ${
              isDark
                ? 'border-white/12 bg-white/[0.08] hover:bg-white/[0.15]'
                : 'border-slate-900/12 bg-white/80 hover:bg-white'
            }`}
          >
            <span
              className="inline-block h-2.5 w-5 rounded-full border"
              style={{
                backgroundColor: isDark ? '#182436' : '#E8F2FF',
                borderColor: accentColor,
              }}
            />
            <span className="hidden text-[11px] font-medium sm:inline">Island Tray</span>
          </button>

          <AnimatePresence>
            {trayMenuOpen && (
              <motion.div
                initial={{ opacity: 0, y: 8 }}
                animate={{ opacity: 1, y: 0 }}
                exit={{ opacity: 0, y: 8 }}
                transition={{ duration: 0.14 }}
                className={`absolute right-0 bottom-12 w-56 space-y-1 rounded-2xl border p-2 shadow-2xl backdrop-blur-2xl ${menuSurface}`}
              >
                <button
                  onClick={() => {
                    onToggleIslandExpand();
                    setTrayMenuOpen(false);
                  }}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <Zap className="h-3.5 w-3.5" style={{ color: accentColor }} />
                  <span>Expand / Collapse Island</span>
                </button>
                <button
                  onClick={() => {
                    onToggleIslandHidden();
                    setTrayMenuOpen(false);
                  }}
                  className="flex w-full items-center justify-between gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <span className="flex items-center gap-2">
                    {isIslandHidden ? <Eye className="h-3.5 w-3.5" /> : <EyeOff className="h-3.5 w-3.5" />}
                    <span>{isIslandHidden ? 'Enable Island' : 'Disable Island'}</span>
                  </span>
                  <span className="font-mono-num text-[10px] opacity-60">Ctrl+Alt+I</span>
                </button>
                <button
                  onClick={() => {
                    onOpenIslandSettings();
                    setTrayMenuOpen(false);
                  }}
                  className="flex w-full items-center gap-2 rounded-xl px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                >
                  <Settings className="h-3.5 w-3.5" />
                  <span>Island Settings</span>
                </button>
              </motion.div>
            )}
          </AnimatePresence>

          <div className="flex items-center gap-2 opacity-85">
            {isMuted || volume === 0 ? <VolumeX className="h-3.5 w-3.5" /> : <Volume2 className="h-3.5 w-3.5" />}
            <span className="font-mono-num text-[11px]">{batteryPercent}%</span>
          </div>

          <div className="text-right leading-tight">
            <div className="font-mono-num text-[11.5px] font-medium">{timeText}</div>
            <div className="font-mono-num text-[10px] opacity-65">{dateText}</div>
          </div>
        </div>
      </div>
    </div>
  );
};
