import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Activity,
  BatteryCharging,
  BatteryLow,
  Bell,
  ChevronUp,
  Clipboard,
  EyeOff,
  FileText,
  Grid,
  Music2,
  Pause,
  Rocket,
  Settings,
  Sliders,
  Timer,
  Volume2,
  VolumeX,
  Zap,
} from 'lucide-react';
import { AnimatePresence, motion } from 'motion/react';
import { DesktopEnvironment, DesktopWindowItem } from './components/DesktopEnvironment';
import { LiquidGlassSurface } from './components/LiquidGlassSurface';
import { AudioDisplayModule } from './components/modules/AudioDisplayModule';
import { ClipboardModule } from './components/modules/ClipboardModule';
import { FocusPhase, FocusTimerModule } from './components/modules/FocusTimerModule';
import { LauncherModule } from './components/modules/LauncherModule';
import { MediaModule } from './components/modules/MediaModule';
import { NotificationsModule } from './components/modules/NotificationsModule';
import { QuickNotesModule } from './components/modules/QuickNotesModule';
import { QuickSettingsModule } from './components/modules/QuickSettingsModule';
import { SettingsModule } from './components/modules/SettingsModule';
import { SystemMonitorModule } from './components/modules/SystemMonitorModule';
import {
  ClipboardItem,
  DEFAULT_SETTINGS,
  EventBanner,
  IslandMode,
  IslandSettings,
  LauncherApp,
  MediaTrack,
  ModuleId,
  NotificationEntry,
  QuickNote,
  QuickShortcut,
  SystemMetrics,
} from './types/island';
import { audioEngine } from './utils/audioEngine';
import { detectSensitiveReason } from './utils/sensitiveFilter';

const STORAGE_KEYS = {
  settings: 'liquid_island_settings_v1',
  apps: 'liquid_island_launcher_v1',
  notes: 'liquid_island_notes_v1',
  clipboard: 'liquid_island_clipboard_v1',
  shortcuts: 'liquid_island_shortcuts_v1',
};

const MEDIA_TRACKS: MediaTrack[] = [
  {
    id: 'track-1',
    sessionName: 'Spotify',
    mediaKind: 'audio',
    title: 'Glacier Glass',
    artist: 'Nordic Drift',
    album: 'Still Horizon',
    durationSec: 218,
    artwork: '/src/assets/images/album_cover_one_1796480308339.jpg',
    dominantColor: '#67B8FF',
    appBadgeColor: '#1DB954',
    chordHz: [220, 261.63, 329.63, 392.0],
  },
  {
    id: 'track-2',
    sessionName: 'Google Chrome',
    mediaKind: 'browser',
    title: 'Sunlit Atrium (4K Session)',
    artist: 'Klara Lind · YouTube',
    album: 'Refractions Live',
    durationSec: 186,
    artwork: '/src/assets/images/album_cover_two_1796480308549.jpg',
    dominantColor: '#F59E6C',
    appBadgeColor: '#4285F4',
    chordHz: [174.61, 220.0, 261.63, 329.63],
  },
  {
    id: 'track-3',
    sessionName: 'VLC media player',
    mediaKind: 'video',
    title: 'Midnight_Coastline_HDR.mkv',
    artist: 'Local Video (No Thumbnail Fallback)',
    album: '',
    durationSec: 342,
    artwork: undefined,
    dominantColor: '#A78BFA',
    appBadgeColor: '#FF8800',
    chordHz: [196.0, 246.94, 293.66, 392.0],
  },
];

const BUILT_IN_SHORTCUTS: QuickShortcut[] = [
  { id: 'wifi', label: 'Wi-Fi', description: 'Open Windows Wi-Fi settings page', uri: 'ms-settings:network-wifi', iconKey: 'wifi' },
  { id: 'bt', label: 'Bluetooth', description: 'Open Windows Bluetooth & devices page', uri: 'ms-settings:bluetooth', iconKey: 'bluetooth' },
  { id: 'sound', label: 'Sound', description: 'Open Windows Sound & output devices page', uri: 'ms-settings:sound', iconKey: 'sound' },
  { id: 'display', label: 'Display', description: 'Open Windows Display & HDR settings page', uri: 'ms-settings:display', iconKey: 'display' },
  { id: 'settings', label: 'Settings', description: 'Open Windows Settings home', uri: 'ms-settings:', iconKey: 'settings' },
  { id: 'explorer', label: 'Files', description: 'Open File Explorer', uri: 'explorer.exe', iconKey: 'explorer' },
  { id: 'taskmgr', label: 'Task Manager', description: 'Open Windows Task Manager', uri: 'taskmgr.exe', iconKey: 'taskmgr' },
  { id: 'calc', label: 'Calculator', description: 'Open Windows Calculator', uri: 'calc.exe', iconKey: 'calc' },
  { id: 'cal', label: 'Calendar', description: 'Open Windows Date & Time settings page', uri: 'ms-settings:dateandtime', iconKey: 'calendar' },
  { id: 'snip', label: 'Snip', description: 'Open Windows Snipping Tool capture', uri: 'ms-screenclip:', iconKey: 'snip' },
];

const ALL_TABS: Array<{ id: ModuleId; label: string; icon: React.ComponentType<{ className?: string }> }> = [
  { id: 'launcher', label: 'Apps', icon: Grid },
  { id: 'media', label: 'Media', icon: Music2 },
  { id: 'audio', label: 'Audio', icon: Sliders },
  { id: 'notifications', label: 'Alerts', icon: Bell },
  { id: 'monitor', label: 'System', icon: Activity },
  { id: 'focus', label: 'Focus', icon: Timer },
  { id: 'clipboard', label: 'Clip', icon: Clipboard },
  { id: 'notes', label: 'Notes', icon: FileText },
  { id: 'quick', label: 'Quick', icon: Zap },
  { id: 'settings', label: 'Settings', icon: Settings },
];

function loadJson<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key);
    if (!raw) return fallback;
    return JSON.parse(raw) as T;
  } catch {
    return fallback;
  }
}

export default function App() {
  const [settings, setSettings] = useState<IslandSettings>(() => ({
    ...DEFAULT_SETTINGS,
    ...loadJson<Partial<IslandSettings>>(STORAGE_KEYS.settings, {}),
  }));
  const [systemPrefersDark, setSystemPrefersDark] = useState(
    () => window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? true
  );

  const [mode, setMode] = useState<IslandMode>('compact');
  const [activeModule, setActiveModule] = useState<ModuleId>('launcher');
  const [isHiddenByUser, setIsHiddenByUser] = useState(false);
  const [maximizedBrowserOpen, setMaximizedBrowserOpen] = useState(false);
  const [openWindows, setOpenWindows] = useState<DesktopWindowItem[]>([]);

  // Live Clock
  const [now, setNow] = useState(() => new Date());

  // Event Peek Banner & Hover Expand/Shrink Timers
  const [eventBanner, setEventBanner] = useState<EventBanner | null>(null);
  const bannerTimerRef = useRef<number | null>(null);
  const hoverExpandTimerRef = useRef<number | null>(null);
  const hoverCollapseTimerRef = useRef<number | null>(null);
  const islandHostRef = useRef<HTMLDivElement | null>(null);

  // Module States (all persisted locally)
  const [apps, setApps] = useState<LauncherApp[]>(() => loadJson<LauncherApp[]>(STORAGE_KEYS.apps, []));
  const [notes, setNotes] = useState<QuickNote[]>(() =>
    loadJson<QuickNote[]>(STORAGE_KEYS.notes, [
      {
        id: 'welcome-note',
        title: 'Quick Scratchpad',
        content: 'Notes autosave locally across refreshes. Pin important notes to keep them at the top.',
        isPinned: true,
        updatedAt: '09:00',
      },
    ])
  );
  const [clipboardItems, setClipboardItems] = useState<ClipboardItem[]>(() =>
    loadJson<ClipboardItem[]>(STORAGE_KEYS.clipboard, [
      {
        id: 'clip-1',
        text: 'dotnet publish -c Release -r win-x64 --self-contained true',
        capturedAt: '09:14:22',
        isPinned: true,
      },
    ])
  );
  const [shortcuts, setShortcuts] = useState<QuickShortcut[]>(() => {
    const custom = loadJson<QuickShortcut[]>(STORAGE_KEYS.shortcuts, []);
    return [...BUILT_IN_SHORTCUTS, ...custom];
  });

  // Media + Volume + Brightness
  const [trackIdx, setTrackIdx] = useState(0);
  const [isPlaying, setIsPlaying] = useState(false);
  const [hasRecentlyPlayed, setHasRecentlyPlayed] = useState(false);
  const [mediaPosSec, setMediaPosSec] = useState(42);
  const [volume, setVolume] = useState(68);
  const [isMuted, setIsMuted] = useState(false);
  const [brightness, setBrightness] = useState(96);

  // Notifications
  const [nativePermission, setNativePermission] = useState<'allowed' | 'denied'>('allowed');
  const [notifications, setNotifications] = useState<NotificationEntry[]>([
    {
      id: 'n-init',
      source: 'windows',
      appName: 'Windows Security',
      title: 'Quick scan summary',
      body: 'No threats found on your workstation.',
      timestamp: '09:10',
      read: false,
    },
  ]);

  // System Telemetry
  const [metrics, setMetrics] = useState<SystemMetrics>({
    cpuPercent: 14.2,
    cpuTempC: null, // Explicitly Unavailable without elevated MSR driver
    gpuPercent: 9.4,
    gpuTempC: 44,
    gpuVramUsedGb: 1.18,
    gpuVramTotalGb: 4.0,
    ramUsedGb: 7.4,
    ramTotalGb: 16,
    batteryPercent: 84,
    isCharging: true,
    netDownKBps: 142.6,
    netUpKBps: 24.3,
  });

  // Focus Timer
  const [focusPhase, setFocusPhase] = useState<FocusPhase>('idle');
  const [focusRemainingSec, setFocusRemainingSec] = useState(settings.focusWorkMinutes * 60);
  const [focusTotalSec, setFocusTotalSec] = useState(settings.focusWorkMinutes * 60);
  const [focusRunning, setFocusRunning] = useState(false);
  const [completedSessions, setCompletedSessions] = useState(0);

  // Effective Dark/Light Theme + <html class="dark"> sync
  const isDark = settings.theme === 'dark' || (settings.theme === 'auto' && systemPrefersDark);

  useEffect(() => {
    document.documentElement.classList.toggle('dark', isDark);
  }, [isDark]);

  useEffect(() => {
    const mq = window.matchMedia?.('(prefers-color-scheme: dark)');
    if (!mq) return;
    const handler = (e: MediaQueryListEvent) => setSystemPrefersDark(e.matches);
    mq.addEventListener('change', handler);
    return () => mq.removeEventListener('change', handler);
  }, []);

  // Persistence
  useEffect(() => {
    localStorage.setItem(STORAGE_KEYS.settings, JSON.stringify(settings));
  }, [settings]);
  useEffect(() => {
    localStorage.setItem(STORAGE_KEYS.apps, JSON.stringify(apps));
  }, [apps]);
  useEffect(() => {
    localStorage.setItem(STORAGE_KEYS.notes, JSON.stringify(notes));
  }, [notes]);
  useEffect(() => {
    localStorage.setItem(STORAGE_KEYS.clipboard, JSON.stringify(clipboardItems));
  }, [clipboardItems]);
  useEffect(() => {
    localStorage.setItem(STORAGE_KEYS.shortcuts, JSON.stringify(shortcuts.filter((s) => s.isCustom)));
  }, [shortcuts]);

  // Clock timer
  useEffect(() => {
    const id = window.setInterval(() => setNow(new Date()), 5000);
    return () => window.clearInterval(id);
  }, []);

  // Sync audio volume
  useEffect(() => {
    audioEngine.setVolume(volume, isMuted);
  }, [volume, isMuted]);

  // Trigger temporary Event Peek banner when compact
  const triggerEvent = useCallback(
    (banner: Omit<EventBanner, 'id'>, durationMs = 2400) => {
      if (isHiddenByUser || mode === 'expanded') return;
      if (bannerTimerRef.current) window.clearTimeout(bannerTimerRef.current);
      setEventBanner({ ...banner, id: Date.now() });
      setMode('event');
      bannerTimerRef.current = window.setTimeout(() => {
        setEventBanner(null);
        setMode((curr) => (curr === 'event' ? 'compact' : curr));
      }, durationMs);
    },
    [isHiddenByUser, mode]
  );

  // Real Web Audio playback & progress tick
  useEffect(() => {
    const track = MEDIA_TRACKS[trackIdx];
    if (isPlaying && track) {
      audioEngine.start(track.chordHz);
      const id = window.setInterval(() => {
        setMediaPosSec((prev) => (prev + 1 >= track.durationSec ? 0 : prev + 1));
      }, 1000);
      return () => window.clearInterval(id);
    } else {
      audioEngine.stop();
    }
  }, [isPlaying, trackIdx]);

  useEffect(() => () => audioEngine.stop(), []);

  // Focus Timer live tick + completion alert + chime
  useEffect(() => {
    if (!focusRunning) return;
    const id = window.setInterval(() => {
      setFocusRemainingSec((prev) => {
        if (prev <= 1) {
          setFocusRunning(false);
          const finishedWork = focusPhase === 'work';
          if (settings.focusPlaySound) audioEngine.playCompletionChime();

          const nextCompleted = finishedWork ? completedSessions + 1 : completedSessions;
          if (finishedWork) setCompletedSessions(nextCompleted);

          const nextPhase: FocusPhase = finishedWork
            ? nextCompleted % 4 === 0
              ? 'longBreak'
              : 'shortBreak'
            : 'work';
          const nextMins =
            nextPhase === 'work'
              ? settings.focusWorkMinutes
              : nextPhase === 'longBreak'
                ? settings.focusLongBreakMinutes
                : settings.focusShortBreakMinutes;

          setFocusPhase(nextPhase);
          setFocusTotalSec(nextMins * 60);

          const msg = finishedWork
            ? 'Focus session complete. Time for a break.'
            : 'Break finished — ready for your next session.';
          setNotifications((list) => [
            {
              id: crypto.randomUUID(),
              source: 'app',
              appName: 'Liquid Island',
              title: 'Focus Timer Complete',
              body: msg,
              timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
              read: false,
            },
            ...list,
          ]);
          triggerEvent({ title: 'Focus Timer Complete', subtitle: msg, icon: 'timer' }, 3600);
          return nextMins * 60;
        }
        return prev - 1;
      });
    }, 1000);
    return () => window.clearInterval(id);
  }, [
    focusRunning,
    focusPhase,
    completedSessions,
    settings.focusPlaySound,
    settings.focusWorkMinutes,
    settings.focusShortBreakMinutes,
    settings.focusLongBreakMinutes,
    triggerEvent,
  ]);

  // Smooth live System Monitor telemetry updates (respecting refresh rate & resource saving mode)
  useEffect(() => {
    const interval = settings.resourceSavingMode
      ? Math.max(settings.telemetryRefreshMs * 2, 4000)
      : settings.telemetryRefreshMs;

    const id = window.setInterval(() => {
      setMetrics((m) => ({
        ...m,
        cpuPercent: Math.max(3, Math.min(92, m.cpuPercent + (Math.random() - 0.48) * 5.2)),
        gpuPercent: Math.max(1, Math.min(88, m.gpuPercent + (Math.random() - 0.48) * 4.4)),
        gpuTempC: Math.max(38, Math.min(76, Math.round(m.gpuTempC + (Math.random() - 0.5) * 1.4))),
        gpuVramUsedGb: Math.max(0.8, Math.min(3.8, Number((m.gpuVramUsedGb + (Math.random() - 0.5) * 0.06).toFixed(2)))),
        ramUsedGb: Math.max(5.8, Math.min(14.8, Number((m.ramUsedGb + (Math.random() - 0.5) * 0.12).toFixed(1)))),
        netDownKBps: Math.max(4, Number((m.netDownKBps + (Math.random() - 0.47) * 95).toFixed(1))),
        netUpKBps: Math.max(2, Number((m.netUpKBps + (Math.random() - 0.47) * 28).toFixed(1))),
      }));
    }, interval);

    return () => window.clearInterval(id);
  }, [settings.telemetryRefreshMs, settings.resourceSavingMode]);

  // Global Hotkeys: Alt+Ctrl+I (Enable/Disable Island), Ctrl+Alt+Space (Toggle Expand), Esc (Collapse) & Copy capture
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.ctrlKey && e.altKey && (e.code === 'KeyI' || e.key.toLowerCase() === 'i')) {
        e.preventDefault();
        if (hoverExpandTimerRef.current) window.clearTimeout(hoverExpandTimerRef.current);
        if (hoverCollapseTimerRef.current) window.clearTimeout(hoverCollapseTimerRef.current);
        setEventBanner(null);
        setIsHiddenByUser((hidden) => {
          const nextHidden = !hidden;
          setMode('compact');
          return nextHidden;
        });
      } else if (e.key === 'Escape' && mode === 'expanded') {
        setMode('compact');
      } else if (e.ctrlKey && e.altKey && e.code === 'Space') {
        e.preventDefault();
        setIsHiddenByUser(false);
        setMode((curr) => (curr === 'expanded' ? 'compact' : 'expanded'));
      }
    };

    const onCopy = () => {
      if (!settings.clipboardMonitoring) return;
      const sel = window.getSelection()?.toString().trim();
      if (!sel) return;
      if (settings.ignoreSensitiveClipboard && detectSensitiveReason(sel)) return;
      captureClipboardText(sel);
    };

    window.addEventListener('keydown', onKeyDown);
    window.addEventListener('copy', onCopy);
    return () => {
      window.removeEventListener('keydown', onKeyDown);
      window.removeEventListener('copy', onCopy);
    };
  }, [mode, settings.clipboardMonitoring, settings.ignoreSensitiveClipboard]);

  useEffect(() => {
    return () => {
      if (hoverExpandTimerRef.current) window.clearTimeout(hoverExpandTimerRef.current);
      if (hoverCollapseTimerRef.current) window.clearTimeout(hoverCollapseTimerRef.current);
    };
  }, []);

  const handleIslandHoverEnter = useCallback(() => {
    if (hoverCollapseTimerRef.current) {
      window.clearTimeout(hoverCollapseTimerRef.current);
      hoverCollapseTimerRef.current = null;
    }
    if (isHiddenByUser) return;
    if (mode !== 'expanded') {
      if (hoverExpandTimerRef.current) window.clearTimeout(hoverExpandTimerRef.current);
      hoverExpandTimerRef.current = window.setTimeout(() => {
        setEventBanner(null);
        setMode('expanded');
      }, 70);
    }
  }, [isHiddenByUser, mode]);

  const handleIslandHoverLeave = useCallback(() => {
    if (hoverExpandTimerRef.current) {
      window.clearTimeout(hoverExpandTimerRef.current);
      hoverExpandTimerRef.current = null;
    }
    if (hoverCollapseTimerRef.current) window.clearTimeout(hoverCollapseTimerRef.current);
    hoverCollapseTimerRef.current = window.setTimeout(() => {
      // Keep open if user is actively interacting with a native dropdown/text input inside the island
      const active = document.activeElement;
      const isEditingInside =
        active instanceof HTMLElement &&
        islandHostRef.current?.contains(active) &&
        (active.tagName === 'SELECT' || active.tagName === 'INPUT' || active.tagName === 'TEXTAREA');

      if (!isEditingInside) {
        setMode((curr) => (curr === 'expanded' ? 'compact' : curr));
      }
    }, 240);
  }, []);

  const captureClipboardText = (text: string) => {
    setClipboardItems((prev) => {
      const deduped = prev.filter((item) => item.text !== text);
      const entry: ClipboardItem = {
        id: crypto.randomUUID(),
        text,
        capturedAt: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' }),
        isPinned: false,
      };
      return [entry, ...deduped].slice(0, settings.clipboardMaxItems);
    });
  };

  // Enabled expanded tabs
  const visibleTabs = useMemo(
    () => ALL_TABS.filter((t) => t.id === 'settings' || settings.enabledModules[t.id]),
    [settings.enabledModules]
  );

  useEffect(() => {
    if (!visibleTabs.some((t) => t.id === activeModule)) {
      setActiveModule(visibleTabs[0]?.id ?? 'settings');
    }
  }, [visibleTabs, activeModule]);

  // Context-aware Compact Mode slot budget (never crowds everything at once)
  const unreadCount = notifications.filter((n) => !n.read).length;
  const hasActiveFocus = focusPhase !== 'idle' && (focusRunning || focusRemainingSec < focusTotalSec);

  const compactSlots = useMemo(() => {
    const budget = settings.maxCompactWidgets;
    let used = 0;
    const take = (cond: boolean) => {
      if (cond && used < budget) {
        used++;
        return true;
      }
      return false;
    };
    return {
      clock: take(settings.showCompactClock),
      focus: take(settings.showCompactFocusTimer && hasActiveFocus),
      media: take(settings.showCompactMedia && settings.showArtworkInCompact && (isPlaying || hasRecentlyPlayed)),
      notif: take(settings.showCompactNotificationDot && unreadCount > 0),
      battery: take(settings.showCompactBattery),
      telemetry: take(settings.showCompactTelemetry),
    };
  }, [settings, hasActiveFocus, isPlaying, hasRecentlyPlayed, unreadCount]);

  const openDesktopWindow = (title: string, subtitle: string, uriOrPath: string, accent: string) => {
    setOpenWindows((prev) => {
      const existing = prev.find((w) => w.uriOrPath === uriOrPath);
      if (existing) return prev;
      return [...prev.slice(-2), { id: crypto.randomUUID(), title, subtitle, uriOrPath, accent }];
    });
  };

  const handleSelectModule = (id: ModuleId) => {
    setActiveModule(id);
    if (id === 'notifications') {
      setNotifications((prev) => prev.map((n) => ({ ...n, read: true })));
    }
  };

  const handleTogglePlay = () => {
    const nextPlaying = !isPlaying;
    setIsPlaying(nextPlaying);
    setHasRecentlyPlayed(true);
    const t = MEDIA_TRACKS[trackIdx];
    triggerEvent({
      title: nextPlaying ? t.title : 'Media Paused',
      subtitle: nextPlaying ? `${t.artist} · ${t.sessionName}` : t.sessionName,
      icon: 'music',
    });
  };

  const handleVolumeChange = (val: number, fromExternal = false) => {
    const clamped = Math.max(0, Math.min(100, val));
    setVolume(clamped);
    if (clamped > 0 && isMuted) setIsMuted(false);
    if (fromExternal) {
      triggerEvent({
        title: `Volume ${clamped}%`,
        subtitle: 'Master CoreAudio output',
        icon: clamped === 0 ? 'mute' : 'volume',
      });
    }
  };

  const timeText = now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  const dateText = now.toLocaleDateString([], { month: 'short', day: 'numeric' });
  const focusCompactText = `${Math.floor(focusRemainingSec / 60)
    .toString()
    .padStart(2, '0')}:${(focusRemainingSec % 60).toString().padStart(2, '0')}`;

  const islandVisible = !isHiddenByUser && !(settings.autoHideOnMaximized && maximizedBrowserOpen && mode !== 'expanded');
  const activeTrack = MEDIA_TRACKS[trackIdx];

  return (
    <div className="relative h-screen w-screen overflow-hidden">
      {/* Live Windows 11 Desktop Canvas */}
      <DesktopEnvironment
        isDark={isDark}
        brightness={brightness}
        volume={volume}
        isMuted={isMuted}
        batteryPercent={metrics.batteryPercent}
        isCharging={metrics.isCharging}
        timeText={timeText}
        dateText={dateText}
        accentColor={settings.accentColor}
        isIslandHidden={isHiddenByUser}
        maximizedBrowserOpen={maximizedBrowserOpen}
        openWindows={openWindows}
        onDesktopBackgroundClick={() => {
          if (mode === 'expanded' && settings.autoCollapseOutside) {
            setMode('compact');
          }
        }}
        onToggleIslandExpand={() => {
          setIsHiddenByUser(false);
          setMode((curr) => (curr === 'expanded' ? 'compact' : 'expanded'));
        }}
        onToggleIslandHidden={() => {
          setIsHiddenByUser((v) => !v);
          setMode('compact');
        }}
        onOpenIslandSettings={() => {
          setIsHiddenByUser(false);
          setActiveModule('settings');
          setMode('expanded');
        }}
        onToggleMaximizedBrowser={() => setMaximizedBrowserOpen((v) => !v)}
        onCloseWindow={(id) => setOpenWindows((prev) => prev.filter((w) => w.id !== id))}
        onSimulateVolumeStep={(delta) => handleVolumeChange(volume + delta, true)}
        onSimulateChargerToggle={() => {
          setMetrics((m) => {
            const nextCharging = !m.isCharging;
            triggerEvent({
              title: nextCharging ? 'Charger Connected' : 'On Battery Power',
              subtitle: `${m.batteryPercent}% remaining`,
              icon: nextCharging ? 'charger' : 'battery',
            });
            return { ...m, isCharging: nextCharging };
          });
        }}
        onSimulateLowBattery={() => {
          setMetrics((m) => ({ ...m, batteryPercent: 12, isCharging: false }));
          triggerEvent(
            {
              title: 'Low Battery (12%)',
              subtitle: 'Connect charger soon',
              icon: 'battery',
            },
            3400
          );
        }}
        onSimulateWindowsNotification={() => {
          if (nativePermission === 'denied') {
            triggerEvent({
              title: 'Listener Permission Denied',
              subtitle: 'Grant Windows access in Alerts tab',
              icon: 'notification',
            });
            return;
          }
          const entry: NotificationEntry = {
            id: crypto.randomUUID(),
            source: 'windows',
            appName: 'Mail & Calendar',
            title: 'Design Review in 10 minutes',
            body: 'Conference Room B · Windows native toast',
            timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
            read: false,
          };
          setNotifications((prev) => [entry, ...prev]);
          triggerEvent({ title: entry.title, subtitle: entry.appName, icon: 'notification' }, 3200);
        }}
      />

      {/* Floating Top-Center Liquid Island */}
      <div className="pointer-events-none fixed inset-x-0 top-0 z-40 flex justify-center">
        <AnimatePresence>
          {islandVisible && (
            <motion.div
              ref={islandHostRef}
              initial={{ opacity: 0, y: -18, scale: 0.92 }}
              animate={{ opacity: 1, y: 0, scale: 1 }}
              exit={{ opacity: 0, y: -18, scale: 0.92 }}
              transition={{ type: 'spring', stiffness: 420, damping: 28 }}
              className="pointer-events-auto"
              onMouseDown={(e) => e.stopPropagation()}
            >
              <LiquidGlassSurface
                mode={mode}
                settings={settings}
                isDark={isDark}
                onCompactClick={() => {
                  setEventBanner(null);
                  setMode('expanded');
                }}
                onHoverEnter={handleIslandHoverEnter}
                onHoverLeave={handleIslandHoverLeave}
              >
                {mode !== 'expanded' ? (
                  /* COMPACT PILL OR EVENT PEEK BANNER */
                  <div className="flex h-full w-full items-center justify-between px-4">
                    {mode === 'event' && eventBanner ? (
                      <div className="flex w-full items-center gap-3">
                        <div
                          className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full"
                          style={{ backgroundColor: `${settings.accentColor}2B`, color: settings.accentColor }}
                        >
                          {eventBanner.icon === 'volume' && <Volume2 className="h-4 w-4" />}
                          {eventBanner.icon === 'mute' && <VolumeX className="h-4 w-4 text-red-400" />}
                          {eventBanner.icon === 'music' && <Music2 className="h-4 w-4" />}
                          {eventBanner.icon === 'charger' && <BatteryCharging className="h-4 w-4 text-emerald-400" />}
                          {eventBanner.icon === 'battery' && <BatteryLow className="h-4 w-4 text-amber-400" />}
                          {eventBanner.icon === 'notification' && <Bell className="h-4 w-4" />}
                          {eventBanner.icon === 'timer' && <Timer className="h-4 w-4 text-emerald-400" />}
                          {eventBanner.icon === 'launch' && <Rocket className="h-4 w-4" />}
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="truncate text-xs font-semibold">{eventBanner.title}</div>
                          <div className={`truncate text-[11px] ${isDark ? 'text-slate-300' : 'text-slate-600'}`}>
                            {eventBanner.subtitle}
                          </div>
                        </div>
                      </div>
                    ) : (
                      /* Context-Aware Prioritized Compact Pill */
                      <>
                        {/* Left Slot: Media or Focus Timer */}
                        <div className="flex items-center gap-2.5">
                          {compactSlots.media && activeTrack && (
                            <div className="flex items-center gap-2">
                              <div
                                className="h-[22px] w-[22px] shrink-0 overflow-hidden rounded-[6px] border border-white/20 shadow-sm transition-opacity"
                                style={{ opacity: isPlaying ? 1 : 0.58 }}
                              >
                                {activeTrack.artwork && (settings.preferVideoThumbnails || activeTrack.mediaKind === 'audio') ? (
                                  <img
                                    src={activeTrack.artwork}
                                    alt={activeTrack.title}
                                    referrerPolicy="no-referrer"
                                    className="h-full w-full object-cover"
                                  />
                                ) : (
                                  <div
                                    className="flex h-full w-full items-center justify-center text-[10px] font-semibold text-white"
                                    style={{ backgroundColor: activeTrack.dominantColor }}
                                  >
                                    {activeTrack.title.charAt(0).toUpperCase()}
                                  </div>
                                )}
                              </div>

                              {isPlaying ? (
                                <div className="flex h-3 items-end gap-[2px]" aria-label="Playing">
                                  {[0, 1, 2].map((bar) => (
                                    <motion.span
                                      key={bar}
                                      className="w-[2px] rounded-full"
                                      style={{ backgroundColor: activeTrack.dominantColor || settings.accentColor }}
                                      animate={
                                        settings.resourceSavingMode || settings.animationQuality === 'reduced'
                                          ? { height: bar === 1 ? 10 : 6 }
                                          : { height: [4, bar === 1 ? 11 : 9, 5] }
                                      }
                                      transition={{
                                        duration: 0.55 + bar * 0.12,
                                        repeat: Infinity,
                                        repeatType: 'reverse',
                                        ease: 'easeInOut',
                                      }}
                                    />
                                  ))}
                                </div>
                              ) : (
                                <Pause className="h-3 w-3 opacity-70" />
                              )}
                            </div>
                          )}

                          {compactSlots.focus && (
                            <div className="flex items-center gap-1.5">
                              <Timer className="h-3.5 w-3.5" style={{ color: settings.accentColor }} />
                              <span className="font-mono-num text-xs font-semibold">{focusCompactText}</span>
                            </div>
                          )}
                        </div>

                        {/* Center Slot: Clock / Telemetry */}
                        <div className="flex items-center gap-2.5">
                          {compactSlots.clock && (
                            <span className="font-mono-num text-[13px] font-semibold tracking-tight">
                              {timeText}
                            </span>
                          )}
                          {compactSlots.telemetry && (
                            <span className={`font-mono-num text-[11px] ${isDark ? 'text-slate-300' : 'text-slate-600'}`}>
                              CPU {metrics.cpuPercent.toFixed(0)}% · GPU {metrics.gpuPercent.toFixed(0)}%
                            </span>
                          )}
                        </div>

                        {/* Right Slot: Notification Dot & Battery */}
                        <div className="flex items-center gap-2.5">
                          {compactSlots.notif && (
                            <span
                              title={`${unreadCount} unread notification${unreadCount === 1 ? '' : 's'}`}
                              className="h-2 w-2 rounded-full"
                              style={{ backgroundColor: settings.accentColor }}
                            />
                          )}
                          {compactSlots.battery && (
                            <div className="flex items-center gap-1">
                              {metrics.isCharging && <BatteryCharging className="h-3.5 w-3.5 text-emerald-400" />}
                              <span className={`font-mono-num text-[11.5px] font-medium ${isDark ? 'text-slate-200' : 'text-slate-700'}`}>
                                {metrics.batteryPercent}%
                              </span>
                            </div>
                          )}
                        </div>
                      </>
                    )}
                  </div>
                ) : (
                  /* EXPANDED LIQUID GLASS PANEL */
                  <div className="flex h-full w-full flex-col p-4">
                    {/* Top Module Navigation Strip + Hide / Collapse */}
                    <div className="mb-3 flex items-center justify-between gap-2">
                      <div className="glass-scroll flex min-w-0 flex-1 items-center gap-1 overflow-x-auto pb-0.5">
                        {visibleTabs.map((tab) => {
                          const Icon = tab.icon;
                          const active = activeModule === tab.id;
                          return (
                            <button
                              key={tab.id}
                              onClick={() => handleSelectModule(tab.id)}
                              className={`flex shrink-0 items-center gap-1.5 rounded-xl border px-2.5 py-1.5 text-[11.5px] font-medium whitespace-nowrap transition ${
                                active
                                  ? ''
                                  : isDark
                                    ? 'border-transparent text-slate-300 hover:bg-white/[0.08] hover:text-white'
                                    : 'border-transparent text-slate-600 hover:bg-white/60 hover:text-slate-900'
                              }`}
                              style={
                                active
                                  ? {
                                      backgroundColor: `${settings.accentColor}2A`,
                                      borderColor: `${settings.accentColor}88`,
                                    }
                                  : undefined
                              }
                            >
                              <Icon className="h-3.5 w-3.5" />
                              <span>{tab.label}</span>
                            </button>
                          );
                        })}
                      </div>

                      <div className="flex shrink-0 items-center gap-1">
                        <button
                          onClick={() => {
                            setIsHiddenByUser(true);
                            setMode('compact');
                          }}
                          title="Temporarily hide to system tray"
                          className={`flex h-7 w-7 items-center justify-center rounded-lg border transition ${
                            isDark
                              ? 'border-white/12 bg-white/[0.06] hover:bg-white/[0.14]'
                              : 'border-slate-900/10 bg-white/60 hover:bg-white'
                          }`}
                        >
                          <EyeOff className="h-3.5 w-3.5" />
                        </button>
                        <button
                          onClick={() => setMode('compact')}
                          title="Collapse to compact pill (Esc)"
                          className={`flex h-7 w-7 items-center justify-center rounded-lg border transition ${
                            isDark
                              ? 'border-white/12 bg-white/[0.06] hover:bg-white/[0.14]'
                              : 'border-slate-900/10 bg-white/60 hover:bg-white'
                          }`}
                        >
                          <ChevronUp className="h-4 w-4" />
                        </button>
                      </div>
                    </div>

                    {/* Active Module View */}
                    <div className="min-h-0 flex-1">
                      {activeModule === 'launcher' && (
                        <LauncherModule
                          apps={apps}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onUpdateApps={setApps}
                          onLaunchApp={(app) => {
                            openDesktopWindow(app.name, `Launched from Liquid Island (${app.category})`, app.targetPath, app.iconAccent);
                            setMode('compact');
                            setTimeout(() => {
                              triggerEvent({
                                title: `Launching ${app.name}`,
                                subtitle: app.targetPath,
                                icon: 'launch',
                              });
                            }, 180);
                          }}
                        />
                      )}

                      {activeModule === 'media' && (
                        <MediaModule
                          tracks={MEDIA_TRACKS}
                          activeTrackIndex={trackIdx}
                          isPlaying={isPlaying}
                          positionSec={mediaPosSec}
                          isDark={isDark}
                          settings={settings}
                          onSelectTrack={(i) => {
                            setTrackIdx(i);
                            setMediaPosSec(0);
                          }}
                          onTogglePlay={handleTogglePlay}
                          onNext={() => {
                            setTrackIdx((i) => (i + 1) % MEDIA_TRACKS.length);
                            setMediaPosSec(0);
                          }}
                          onPrev={() => {
                            setTrackIdx((i) => (i - 1 + MEDIA_TRACKS.length) % MEDIA_TRACKS.length);
                            setMediaPosSec(0);
                          }}
                          onSeek={setMediaPosSec}
                        />
                      )}

                      {activeModule === 'audio' && (
                        <AudioDisplayModule
                          volume={volume}
                          isMuted={isMuted}
                          brightness={brightness}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onVolumeChange={(v) => handleVolumeChange(v, false)}
                          onToggleMute={() => setIsMuted((m) => !m)}
                          onBrightnessChange={setBrightness}
                          onOpenSystemPage={(label, uri) =>
                            openDesktopWindow(label, 'Windows Settings page opened', uri, settings.accentColor)
                          }
                        />
                      )}

                      {activeModule === 'notifications' && (
                        <NotificationsModule
                          notifications={notifications}
                          nativePermission={nativePermission}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onTogglePermission={setNativePermission}
                          onRemove={(id) => setNotifications((list) => list.filter((n) => n.id !== id))}
                          onClearAll={() => setNotifications([])}
                          onOpenSystemPage={(label, uri) =>
                            openDesktopWindow(label, 'Windows Privacy Settings page opened', uri, settings.accentColor)
                          }
                        />
                      )}

                      {activeModule === 'monitor' && (
                        <SystemMonitorModule
                          metrics={metrics}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          refreshMs={settings.telemetryRefreshMs}
                          resourceSaving={settings.resourceSavingMode}
                        />
                      )}

                      {activeModule === 'focus' && (
                        <FocusTimerModule
                          phase={focusPhase}
                          remainingSec={focusRemainingSec}
                          totalSec={focusTotalSec}
                          isRunning={focusRunning}
                          completedSessions={completedSessions}
                          workMin={settings.focusWorkMinutes}
                          shortBreakMin={settings.focusShortBreakMinutes}
                          longBreakMin={settings.focusLongBreakMinutes}
                          playSound={settings.focusPlaySound}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onToggleRun={() => {
                            if (focusPhase === 'idle') {
                              setFocusPhase('work');
                              setFocusTotalSec(settings.focusWorkMinutes * 60);
                              setFocusRemainingSec(settings.focusWorkMinutes * 60);
                            }
                            setFocusRunning((r) => !r);
                          }}
                          onReset={() => {
                            setFocusRunning(false);
                            setFocusPhase('idle');
                            setFocusTotalSec(settings.focusWorkMinutes * 60);
                            setFocusRemainingSec(settings.focusWorkMinutes * 60);
                          }}
                          onSkip={() => {
                            setFocusRunning(false);
                            const next: FocusPhase = focusPhase === 'work' ? 'shortBreak' : 'work';
                            const mins = next === 'work' ? settings.focusWorkMinutes : settings.focusShortBreakMinutes;
                            setFocusPhase(next);
                            setFocusTotalSec(mins * 60);
                            setFocusRemainingSec(mins * 60);
                          }}
                          onUpdateConfig={(w, s, l, sound) => {
                            setSettings((prev) => ({
                              ...prev,
                              focusWorkMinutes: w,
                              focusShortBreakMinutes: s,
                              focusLongBreakMinutes: l,
                              focusPlaySound: sound,
                            }));
                            if (!focusRunning && focusPhase === 'idle') {
                              setFocusTotalSec(w * 60);
                              setFocusRemainingSec(w * 60);
                            }
                          }}
                        />
                      )}

                      {activeModule === 'clipboard' && (
                        <ClipboardModule
                          items={clipboardItems}
                          monitoring={settings.clipboardMonitoring}
                          ignoreSensitive={settings.ignoreSensitiveClipboard}
                          maxItems={settings.clipboardMaxItems}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onToggleMonitoring={() =>
                            setSettings((prev) => ({ ...prev, clipboardMonitoring: !prev.clipboardMonitoring }))
                          }
                          onCaptureText={captureClipboardText}
                          onTogglePin={(id) =>
                            setClipboardItems((prev) =>
                              prev.map((i) => (i.id === id ? { ...i, isPinned: !i.isPinned } : i))
                            )
                          }
                          onDelete={(id) => setClipboardItems((prev) => prev.filter((i) => i.id !== id))}
                          onClearUnpinned={() => setClipboardItems((prev) => prev.filter((i) => i.isPinned))}
                          onClearAll={() => setClipboardItems([])}
                        />
                      )}

                      {activeModule === 'notes' && (
                        <QuickNotesModule
                          notes={notes}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onUpdateNotes={setNotes}
                        />
                      )}

                      {activeModule === 'quick' && (
                        <QuickSettingsModule
                          shortcuts={shortcuts}
                          isDark={isDark}
                          accentColor={settings.accentColor}
                          onExecute={(item) =>
                            openDesktopWindow(item.label, `${item.description} (opened Windows page)`, item.uri, settings.accentColor)
                          }
                          onAddCustom={(label, uri) =>
                            setShortcuts((prev) => [
                              ...prev,
                              {
                                id: crypto.randomUUID(),
                                label,
                                description: `Open ${uri}`,
                                uri,
                                iconKey: 'custom',
                                isCustom: true,
                              },
                            ])
                          }
                          onRemoveCustom={(id) => setShortcuts((prev) => prev.filter((s) => s.id !== id))}
                        />
                      )}

                      {activeModule === 'settings' && (
                        <SettingsModule
                          settings={settings}
                          isDark={isDark}
                          onPatch={(patch) => setSettings((prev) => ({ ...prev, ...patch }))}
                          onReset={() => setSettings(DEFAULT_SETTINGS)}
                        />
                      )}
                    </div>
                  </div>
                )}
              </LiquidGlassSurface>
            </motion.div>
          )}
        </AnimatePresence>
      </div>
    </div>
  );
}
