export type IslandMode = 'compact' | 'event' | 'expanded';

export type ModuleId =
  | 'launcher'
  | 'media'
  | 'audio'
  | 'notifications'
  | 'monitor'
  | 'focus'
  | 'clipboard'
  | 'notes'
  | 'quick'
  | 'settings';

export type ThemePreference = 'dark' | 'light' | 'auto';
export type AnimationQuality = 'high' | 'balanced' | 'reduced';

export interface IslandSettings {
  theme: ThemePreference;
  glassOpacity: number;
  blurIntensity: number;
  reflectionIntensity: number;
  refractionStrength: number;
  accentColor: string;
  compactCornerRadius: number;
  expandedCornerRadius: number;
  animationIntensity: number;

  offsetX: number;
  offsetY: number;
  compactWidth: number;
  compactHeight: number;
  alwaysOnTop: boolean;
  autoCollapseOutside: boolean;
  autoHideOnMaximized: boolean;
  hoverPeek: boolean;
  startWithWindows: boolean;
  hotkeyLabel: string;

  maxCompactWidgets: number;
  showCompactClock: boolean;
  showCompactBattery: boolean;
  showCompactMedia: boolean;
  showCompactNotificationDot: boolean;
  showCompactFocusTimer: boolean;
  showCompactTelemetry: boolean;

  enabledModules: Record<Exclude<ModuleId, 'settings'>, boolean>;

  clipboardMonitoring: boolean;
  clipboardMaxItems: number;
  ignoreSensitiveClipboard: boolean;

  focusWorkMinutes: number;
  focusShortBreakMinutes: number;
  focusLongBreakMinutes: number;
  focusPlaySound: boolean;

  showArtworkInCompact: boolean;
  showArtworkGlow: boolean;
  artworkCornerRadius: number;
  preferVideoThumbnails: boolean;
  artworkCacheSize: number;

  telemetryRefreshMs: number;
  resourceSavingMode: boolean;
  animationQuality: AnimationQuality;
}

export const DEFAULT_SETTINGS: IslandSettings = {
  theme: 'dark',
  glassOpacity: 0.74,
  blurIntensity: 0.88,
  reflectionIntensity: 0.76,
  refractionStrength: 0.65,
  accentColor: '#7AB8FF',
  compactCornerRadius: 22,
  expandedCornerRadius: 30,
  animationIntensity: 1.0,

  offsetX: 0,
  offsetY: 10,
  compactWidth: 310,
  compactHeight: 42,
  alwaysOnTop: true,
  autoCollapseOutside: true,
  autoHideOnMaximized: false,
  hoverPeek: true,
  startWithWindows: true,
  hotkeyLabel: 'Ctrl + Alt + Space',

  maxCompactWidgets: 3,
  showCompactClock: true,
  showCompactBattery: true,
  showCompactMedia: true,
  showCompactNotificationDot: true,
  showCompactFocusTimer: true,
  showCompactTelemetry: false,

  enabledModules: {
    launcher: true,
    media: true,
    audio: true,
    notifications: true,
    monitor: true,
    focus: true,
    clipboard: true,
    notes: true,
    quick: true,
  },

  clipboardMonitoring: true,
  clipboardMaxItems: 35,
  ignoreSensitiveClipboard: true,

  focusWorkMinutes: 25,
  focusShortBreakMinutes: 5,
  focusLongBreakMinutes: 15,
  focusPlaySound: true,

  showArtworkInCompact: true,
  showArtworkGlow: true,
  artworkCornerRadius: 16,
  preferVideoThumbnails: true,
  artworkCacheSize: 20,

  telemetryRefreshMs: 1800,
  resourceSavingMode: false,
  animationQuality: 'high',
};

export interface LauncherApp {
  id: string;
  name: string;
  targetPath: string;
  arguments: string;
  workingDir: string;
  category: string;
  iconGlyph: string;
  iconAccent: string;
  customIconDataUrl?: string;
  isPinned: boolean;
  singleInstance: boolean;
  isValid: boolean;
  isScriptHost?: boolean;
}

export interface DiscoveredApp {
  name: string;
  targetPath: string;
  workingDir: string;
  category: string;
  iconGlyph: string;
  iconAccent: string;
  isScriptHost?: boolean;
}

export interface MediaTrack {
  id: string;
  sessionName: string;
  mediaKind: 'audio' | 'video' | 'browser';
  title: string;
  artist: string;
  album: string;
  durationSec: number;
  artwork?: string;
  dominantColor: string;
  appBadgeColor: string;
  chordHz: number[];
}

export interface NotificationEntry {
  id: string;
  source: 'windows' | 'app';
  appName: string;
  title: string;
  body: string;
  timestamp: string;
  read: boolean;
}

export interface ClipboardItem {
  id: string;
  text: string;
  capturedAt: string;
  isPinned: boolean;
}

export interface QuickNote {
  id: string;
  title: string;
  content: string;
  isPinned: boolean;
  updatedAt: string;
}

export interface QuickShortcut {
  id: string;
  label: string;
  description: string;
  uri: string;
  iconKey: string;
  isCustom?: boolean;
}

export interface EventBanner {
  id: number;
  title: string;
  subtitle: string;
  icon: 'volume' | 'mute' | 'music' | 'battery' | 'charger' | 'notification' | 'timer' | 'launch';
  accent?: string;
}

export interface SystemMetrics {
  cpuPercent: number;
  cpuTempC: number | null;
  gpuPercent: number;
  gpuTempC: number;
  gpuVramUsedGb: number;
  gpuVramTotalGb: number;
  ramUsedGb: number;
  ramTotalGb: number;
  batteryPercent: number;
  isCharging: boolean;
  netDownKBps: number;
  netUpKBps: number;
}
