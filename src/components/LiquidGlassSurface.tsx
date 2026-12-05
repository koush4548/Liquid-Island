import React, { useEffect, useRef, useState } from 'react';
import { motion } from 'motion/react';
import { IslandMode, IslandSettings } from '../types/island';

interface LiquidGlassSurfaceProps {
  mode: IslandMode;
  settings: IslandSettings;
  isDark: boolean;
  onCompactClick: () => void;
  onHoverEnter?: () => void;
  onHoverLeave?: () => void;
  children: React.ReactNode;
}

export const LiquidGlassSurface: React.FC<LiquidGlassSurfaceProps> = ({
  mode,
  settings,
  isDark,
  onCompactClick,
  onHoverEnter,
  onHoverLeave,
  children,
}) => {
  const surfaceRef = useRef<HTMLDivElement>(null);
  const [mouse, setMouse] = useState({ x: 0.5, y: 0.22 });
  const [hovered, setHovered] = useState(false);
  const [pressed, setPressed] = useState(false);
  const [sheenKey, setSheenKey] = useState(0);

  // Trigger a liquid specular sheen sweep across the glass on every mode morph
  useEffect(() => {
    if (!settings.resourceSavingMode && settings.animationQuality !== 'reduced') {
      setSheenKey((k) => k + 1);
    }
  }, [mode, settings.resourceSavingMode, settings.animationQuality]);

  const isExpanded = mode === 'expanded';
  const isEvent = mode === 'event';
  const reducedMotion = settings.animationQuality === 'reduced' || settings.animationIntensity <= 0.1;

  // Compute spring-driven dimensions
  const hoverBonusW = !isExpanded && hovered && settings.hoverPeek && !reducedMotion ? 16 : 0;
  const hoverBonusH = !isExpanded && hovered && settings.hoverPeek && !reducedMotion ? 3 : 0;

  const targetWidth = isExpanded
    ? 600
    : isEvent
      ? Math.max(settings.compactWidth + 82, 372)
      : settings.compactWidth + hoverBonusW;

  const targetHeight = isExpanded
    ? 440
    : isEvent
      ? Math.max(settings.compactHeight + 16, 58)
      : settings.compactHeight + hoverBonusH;

  const targetRadius = isExpanded
    ? settings.expandedCornerRadius
    : Math.min(targetHeight / 2, settings.compactCornerRadius + (isEvent ? 4 : 0));

  // Subtle magnetic pull toward cursor in compact mode (high quality only)
  const magneticPull = !isExpanded && hovered && settings.animationQuality === 'high' && !settings.resourceSavingMode
    ? 3.2 * settings.animationIntensity
    : 0;
  const pullX = (mouse.x - 0.5) * magneticPull;
  const pullY = (mouse.y - 0.5) * (magneticPull * 0.6);

  const springConfig = reducedMotion
    ? { duration: 0.12 }
    : {
        type: 'spring' as const,
        stiffness: 340 + settings.animationIntensity * 80,
        damping: Math.max(20, 31 - settings.animationIntensity * 4),
        mass: 0.85,
      };

  const handleMouseMove = (e: React.MouseEvent<HTMLDivElement>) => {
    if (settings.resourceSavingMode || !surfaceRef.current) return;
    const rect = surfaceRef.current.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return;
    const nx = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
    const ny = Math.max(0, Math.min(1, (e.clientY - rect.top) / rect.height));
    setMouse({ x: nx, y: ny });
  };

  const blurPx = settings.resourceSavingMode ? 6 : Math.round(settings.blurIntensity * 28);
  const satPct = settings.resourceSavingMode ? 115 : Math.round(135 + settings.blurIntensity * 75);
  const reflection = settings.resourceSavingMode ? settings.reflectionIntensity * 0.25 : settings.reflectionIntensity;
  const refractAmt = settings.resourceSavingMode ? 0 : settings.refractionStrength;

  // Neutral frosted glass base with cool blue-white volumetric tint (no neon)
  const baseBg = isDark
    ? `rgba(14, 20, 30, ${settings.glassOpacity * 0.72})`
    : `rgba(244, 248, 255, ${settings.glassOpacity * 0.76})`;

  const rimShadow = isDark
    ? [
        `inset 0 1px 1.5px rgba(235, 246, 255, ${0.46 * reflection + 0.12})`,
        `inset 0 -1.5px 2px rgba(120, 175, 245, ${0.18 * reflection})`,
        `inset 0 0 24px rgba(185, 220, 255, ${0.09 * reflection})`,
        `0 18px 46px rgba(2, 6, 16, 0.56)`,
        `0 4px 14px rgba(2, 6, 16, 0.34)`,
      ].join(', ')
    : [
        `inset 0 1.5px 2px rgba(255, 255, 255, ${0.88 * reflection + 0.1})`,
        `inset 0 -1.5px 2.5px rgba(95, 145, 205, ${0.22 * reflection})`,
        `inset 0 0 22px rgba(255, 255, 255, ${0.35 * reflection})`,
        `0 18px 44px rgba(15, 32, 58, 0.18)`,
        `0 4px 14px rgba(15, 32, 58, 0.09)`,
      ].join(', ');

  return (
    <>
      {/* SVG optical edge-refraction displacement filter (subtle curved glass bevel distortion) */}
      <svg className="pointer-events-none fixed h-0 w-0" aria-hidden="true">
        <defs>
          <filter id="liquid-glass-bevel" x="-5%" y="-5%" width="110%" height="110%">
            <feTurbulence
              type="fractalNoise"
              baseFrequency="0.012 0.018"
              numOctaves="2"
              seed="7"
              result="noise"
            />
            <feDisplacementMap
              in="SourceGraphic"
              in2="noise"
              scale={Math.round(refractAmt * 14)}
              xChannelSelector="R"
              yChannelSelector="G"
            />
          </filter>
        </defs>
      </svg>

      <motion.div
        ref={surfaceRef}
        onMouseEnter={() => {
          setHovered(true);
          onHoverEnter?.();
        }}
        onMouseLeave={() => {
          setHovered(false);
          setPressed(false);
          setMouse({ x: 0.5, y: 0.22 });
          onHoverLeave?.();
        }}
        onMouseMove={handleMouseMove}
        onMouseDown={() => {
          if (!isExpanded) setPressed(true);
        }}
        onMouseUp={() => {
          if (!isExpanded && pressed) {
            setPressed(false);
            onCompactClick();
          }
        }}
        animate={{
          width: targetWidth,
          height: targetHeight,
          borderRadius: targetRadius,
          x: settings.offsetX + pullX,
          y: settings.offsetY + pullY,
          scaleX: pressed ? 0.965 : 1,
          scaleY: pressed ? 0.945 : 1,
        }}
        transition={springConfig}
        style={{
          background: baseBg,
          backdropFilter: `blur(${blurPx}px) saturate(${satPct}%)`,
          WebkitBackdropFilter: `blur(${blurPx}px) saturate(${satPct}%)`,
          boxShadow: rimShadow,
        }}
        className={`relative overflow-hidden ${isExpanded ? 'cursor-default' : 'cursor-pointer'} ${
          isDark ? 'text-slate-100' : 'text-slate-900'
        }`}
      >
        {/* Layer 1: Volumetric frosted glass gradient + subtle curved refraction rim */}
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0"
          style={{
            borderRadius: 'inherit',
            background: isDark
              ? `linear-gradient(155deg, rgba(230,244,255,${0.17 * reflection}) 0%, rgba(255,255,255,0.02) 42%, rgba(8,14,26,0.22) 100%)`
              : `linear-gradient(155deg, rgba(255,255,255,${0.62 * reflection}) 0%, rgba(240,248,255,0.16) 45%, rgba(165,200,238,${0.18 * reflection}) 100%)`,
          }}
        />

        {/* Layer 2: Simulated glass edge refraction ring (chromatic blue-white lip) */}
        {refractAmt > 0.05 && (
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-0"
            style={{
              borderRadius: 'inherit',
              filter: 'url(#liquid-glass-bevel)',
              border: `1.5px solid ${
                isDark
                  ? `rgba(212, 236, 255, ${0.28 * refractAmt})`
                  : `rgba(255, 255, 255, ${0.72 * refractAmt})`
              }`,
              boxShadow: `inset 0 0 10px ${settings.accentColor}22`,
            }}
          />
        )}

        {/* Layer 3: Cursor-reactive moving specular caustic highlight */}
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0 transition-opacity duration-200"
          style={{
            borderRadius: 'inherit',
            opacity: reflection > 0.02 ? 1 : 0,
            background: `radial-gradient(${isExpanded ? 320 : 180}px circle at ${(mouse.x * 100).toFixed(1)}% ${(
              mouse.y * 100
            ).toFixed(1)}%, ${
              isDark
                ? `rgba(235, 246, 255, ${0.22 * reflection}), ${settings.accentColor}${Math.round(
                    28 * reflection
                  )
                    .toString(16)
                    .padStart(2, '0')} 38%, transparent 72%`
                : `rgba(255, 255, 255, ${0.64 * reflection}), ${settings.accentColor}${Math.round(
                    24 * reflection
                  )
                    .toString(16)
                    .padStart(2, '0')} 40%, transparent 72%`
            })`,
          }}
        />

        {/* Layer 4: Traveling diagonal highlight sheen on pill <-> panel morph */}
        {!settings.resourceSavingMode && !reducedMotion && reflection > 0.05 && (
          <motion.div
            key={sheenKey}
            aria-hidden="true"
            initial={{ x: '-115%', opacity: 0.85 * reflection }}
            animate={{ x: '135%', opacity: 0 }}
            transition={{ duration: 0.72, ease: [0.16, 1, 0.3, 1] }}
            className="pointer-events-none absolute inset-y-0 w-1/2 skew-x-[-20deg]"
            style={{
              background: isDark
                ? 'linear-gradient(90deg, transparent, rgba(232,246,255,0.26), transparent)'
                : 'linear-gradient(90deg, transparent, rgba(255,255,255,0.68), transparent)',
            }}
          />
        )}

        {/* Layer 5: Luminous outer Fresnel border */}
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0"
          style={{
            borderRadius: 'inherit',
            border: `1px solid ${
              isDark
                ? `rgba(225, 240, 255, ${0.22 + 0.16 * reflection})`
                : `rgba(255, 255, 255, ${0.65 + 0.25 * reflection})`
            }`,
          }}
        />

        {/* Foreground Content */}
        <div className="relative z-10 h-full w-full">{children}</div>
      </motion.div>
    </>
  );
};
