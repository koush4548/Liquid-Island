import React from 'react';
import { Film, Globe, Music2, Pause, Play, SkipBack, SkipForward } from 'lucide-react';
import { AnimatePresence, motion } from 'motion/react';
import { IslandSettings, MediaTrack } from '../../types/island';

interface MediaModuleProps {
  tracks: MediaTrack[];
  activeTrackIndex: number;
  isPlaying: boolean;
  positionSec: number;
  isDark: boolean;
  settings: IslandSettings;
  onSelectTrack: (index: number) => void;
  onTogglePlay: () => void;
  onNext: () => void;
  onPrev: () => void;
  onSeek: (sec: number) => void;
}

function formatTime(sec: number): string {
  const m = Math.floor(sec / 60);
  const s = Math.floor(sec % 60);
  return `${m}:${s.toString().padStart(2, '0')}`;
}

function hashHue(text: string): number {
  let h = 2166136261;
  for (let i = 0; i < text.length; i++) {
    h ^= text.charCodeAt(i);
    h = Math.imul(h, 16777619);
  }
  return Math.abs(h) % 360;
}

function SourceKindGlyph({ kind, className }: { kind: MediaTrack['mediaKind']; className?: string }) {
  if (kind === 'video') return <Film className={className} />;
  if (kind === 'browser') return <Globe className={className} />;
  return <Music2 className={className} />;
}

export const MediaModule: React.FC<MediaModuleProps> = ({
  tracks,
  activeTrackIndex,
  isPlaying,
  positionSec,
  isDark,
  settings,
  onSelectTrack,
  onTogglePlay,
  onNext,
  onPrev,
  onSeek,
}) => {
  const track = tracks[activeTrackIndex];
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';

  if (!track) {
    return (
      <div className="flex h-full flex-col items-center justify-center text-center">
        <Music2 className={`mb-2 h-8 w-8 ${mutedText}`} />
        <div className="text-sm font-semibold">No active Windows media session</div>
        <p className={`mt-1 text-xs ${mutedText}`}>
          Start playback in Spotify, Chrome, Edge, VLC, or Media Player.
        </p>
      </div>
    );
  }

  const enableAnimations =
    !settings.resourceSavingMode &&
    settings.animationQuality !== 'reduced' &&
    settings.animationIntensity > 0.05;

  const useSessionThumbnail =
    Boolean(track.artwork) && (settings.preferVideoThumbnails || track.mediaKind === 'audio');

  const hue = hashHue(track.title || track.sessionName);
  const ambientColor = track.dominantColor || settings.accentColor;
  const showGlow = settings.showArtworkGlow && !settings.resourceSavingMode;

  return (
    <div className="relative flex h-full flex-col justify-between gap-2.5">
      {/* Ambient Dominant-Color Glow Backdrop */}
      {showGlow && (
        <div
          aria-hidden="true"
          className="pointer-events-none absolute -inset-1 rounded-2xl"
          style={{
            background: `radial-gradient(circle at 22% 52%, ${ambientColor}42 0%, ${ambientColor}18 45%, transparent 78%)`,
            transition: enableAnimations ? 'background 520ms ease-in-out' : 'none',
          }}
        />
      )}

      {/* Multi-Session Switcher Chips */}
      <div className="glass-scroll relative z-10 flex items-center gap-1.5 overflow-x-auto pb-0.5">
        {tracks.map((t, idx) => {
          const selected = idx === activeTrackIndex;
          const chipUsesThumb = Boolean(t.artwork) && (settings.preferVideoThumbnails || t.mediaKind === 'audio');
          const chipHue = hashHue(t.title || t.sessionName);

          return (
            <button
              key={t.id}
              onClick={() => onSelectTrack(idx)}
              className={`flex shrink-0 items-center gap-1.5 rounded-xl border px-2.5 py-1 text-[11px] font-medium transition ${
                selected ? '' : surface
              }`}
              style={
                selected
                  ? {
                      backgroundColor: `${ambientColor}28`,
                      borderColor: `${ambientColor}88`,
                    }
                  : undefined
              }
            >
              <span className="flex h-4 w-4 shrink-0 items-center justify-center overflow-hidden rounded">
                {chipUsesThumb && t.artwork ? (
                  <img src={t.artwork} alt="" referrerPolicy="no-referrer" className="h-full w-full object-cover" />
                ) : (
                  <span
                    className="flex h-full w-full items-center justify-center text-[9px] font-semibold text-white"
                    style={{
                      background: `linear-gradient(135deg, hsl(${chipHue} 62% 48%), hsl(${(chipHue + 42) % 360} 68% 30%))`,
                    }}
                  >
                    {(t.title || t.sessionName).charAt(0).toUpperCase()}
                  </span>
                )}
              </span>
              <span className="max-w-28 truncate">{t.sessionName}</span>
              {selected && isPlaying && (
                <span className="h-1.5 w-1.5 rounded-full" style={{ backgroundColor: ambientColor }} />
              )}
            </button>
          );
        })}
      </div>

      {/* Main Artwork + Metadata Card */}
      <div className={`relative z-10 flex items-center gap-4 rounded-2xl border p-3.5 ${surface}`}>
        {/* 128px Artwork with Glass Rim, Crossfade, Paused Dim & Corner Source-App Badge */}
        <div
          className="relative h-32 w-32 shrink-0"
          style={{
            opacity: isPlaying ? 1 : 0.62,
            transition: enableAnimations ? 'opacity 260ms ease' : 'none',
          }}
        >
          <div
            className="relative h-full w-full overflow-hidden border border-white/25 bg-slate-800/60 shadow-lg"
            style={{ borderRadius: `${settings.artworkCornerRadius}px` }}
          >
            <AnimatePresence mode="wait">
              <motion.div
                key={`${track.id}-${useSessionThumbnail ? 'thumb' : 'fallback'}`}
                initial={enableAnimations ? { opacity: 0, scale: 0.96 } : false}
                animate={{ opacity: 1, scale: 1 }}
                exit={enableAnimations ? { opacity: 0 } : undefined}
                transition={{ duration: enableAnimations ? 0.24 : 0 }}
                className="h-full w-full"
              >
                {useSessionThumbnail && track.artwork ? (
                  <img
                    src={track.artwork}
                    alt={`${track.album} artwork`}
                    referrerPolicy="no-referrer"
                    className="h-full w-full object-cover"
                  />
                ) : (
                  <div
                    className="relative flex h-full w-full items-center justify-center text-white"
                    style={{
                      background: `linear-gradient(135deg, hsl(${hue} 60% 46%), hsl(${(hue + 44) % 360} 68% 28%))`,
                    }}
                  >
                    <div
                      className="pointer-events-none absolute inset-0"
                      style={{
                        background: 'radial-gradient(circle at 25% 20%, rgba(255,255,255,0.34), transparent 64%)',
                      }}
                    />
                    <SourceKindGlyph kind={track.mediaKind} className="absolute top-2.5 right-2.5 h-4 w-4 opacity-85" />
                    <span className="text-4xl font-semibold tracking-tight drop-shadow-sm">
                      {(track.title || track.sessionName).charAt(0).toUpperCase()}
                    </span>
                  </div>
                )}
              </motion.div>
            </AnimatePresence>
          </div>

          {/* Source App Corner Badge (shown only when artwork comes from Step 1 session thumbnail) */}
          {useSessionThumbnail && (
            <div
              title={track.sessionName}
              className={`absolute -right-1.5 -bottom-1.5 flex h-7 w-7 items-center justify-center rounded-full border shadow-md ${
                isDark ? 'border-white/25 bg-slate-900/90' : 'border-slate-900/15 bg-white/95'
              }`}
            >
              <SourceKindGlyph kind={track.mediaKind} className="h-3.5 w-3.5" />
            </div>
          )}
        </div>

        <div className="min-w-0 flex-1">
          <div className="mb-1 flex items-center gap-1.5 text-[11px]">
            <SourceKindGlyph kind={track.mediaKind} className="h-3 w-3 opacity-80" />
            <span className={`font-medium ${mutedText}`}>{track.sessionName}</span>
            <span className={mutedText}>·</span>
            <span className="font-medium" style={{ color: ambientColor }}>
              {isPlaying ? 'Playing' : 'Paused'}
            </span>
          </div>

          <div className="truncate text-[15px] font-semibold tracking-tight">{track.title}</div>
          <div className={`truncate text-xs ${mutedText}`}>{track.artist}</div>
          {track.album && (
            <div className={`mt-0.5 truncate text-[11px] opacity-75 ${mutedText}`}>{track.album}</div>
          )}

          {/* Interactive Timeline */}
          <div className="mt-3">
            <input
              type="range"
              min={0}
              max={track.durationSec}
              value={Math.min(positionSec, track.durationSec)}
              onChange={(e) => onSeek(Number(e.target.value))}
              className="glass-slider w-full"
            />
            <div className={`font-mono-num mt-1 flex justify-between text-[10.5px] ${mutedText}`}>
              <span>{formatTime(positionSec)}</span>
              <span>{formatTime(track.durationSec)}</span>
            </div>
          </div>
        </div>
      </div>

      {/* Transport Controls */}
      <div className="relative z-10 flex items-center justify-center gap-3 pb-0.5">
        <button
          onClick={onPrev}
          title="Previous Track"
          className={`flex h-9 w-10 items-center justify-center rounded-xl border transition active:scale-95 ${surface}`}
        >
          <SkipBack className="h-4 w-4" />
        </button>

        <button
          onClick={onTogglePlay}
          title={isPlaying ? 'Pause' : 'Play'}
          className="flex h-10 w-16 items-center justify-center rounded-2xl border transition active:scale-95"
          style={{ backgroundColor: `${ambientColor}30`, borderColor: `${ambientColor}99` }}
        >
          {isPlaying ? <Pause className="h-5 w-5" /> : <Play className="ml-0.5 h-5 w-5" />}
        </button>

        <button
          onClick={onNext}
          title="Next Track"
          className={`flex h-9 w-10 items-center justify-center rounded-xl border transition active:scale-95 ${surface}`}
        >
          <SkipForward className="h-4 w-4" />
        </button>
      </div>
    </div>
  );
};
