import React from 'react';
import { SystemMetrics } from '../../types/island';

interface SystemMonitorModuleProps {
  metrics: SystemMetrics;
  isDark: boolean;
  accentColor: string;
  refreshMs: number;
  resourceSaving: boolean;
}

function formatRate(kbps: number): string {
  return kbps >= 1024 ? `${(kbps / 1024).toFixed(2)} MB/s` : `${kbps.toFixed(1)} KB/s`;
}

export const SystemMonitorModule: React.FC<SystemMonitorModuleProps> = ({
  metrics,
  isDark,
  accentColor,
  refreshMs,
  resourceSaving,
}) => {
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const track = isDark ? 'bg-white/[0.08]' : 'bg-slate-900/[0.08]';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';
  const ramPct = Math.round((metrics.ramUsedGb / metrics.ramTotalGb) * 100);

  return (
    <div className="flex h-full flex-col justify-between gap-2.5">
      <div className="grid grid-cols-2 gap-2.5">
        {/* CPU */}
        <div className={`rounded-2xl border p-3.5 ${surface}`}>
          <div className="flex items-center justify-between text-xs">
            <span className={mutedText}>CPU Load</span>
            <span className={`font-mono-num text-[11px] ${mutedText}`}>
              {metrics.cpuTempC !== null ? `${metrics.cpuTempC}°C` : 'Temp: Unavailable'}
            </span>
          </div>
          <div className="font-mono-num mt-1.5 text-2xl font-semibold tracking-tight">
            {metrics.cpuPercent.toFixed(1)}%
          </div>
          <div className={`mt-2 h-1.5 w-full overflow-hidden rounded-full ${track}`}>
            <div
              className="h-full rounded-full transition-all duration-500"
              style={{ width: `${metrics.cpuPercent}%`, backgroundColor: accentColor }}
            />
          </div>
          <div className={`mt-1.5 text-[10.5px] ${mutedText}`}>Win32 GetSystemTimes · Standard user</div>
        </div>

        {/* NVIDIA RTX 2050 GPU (NVML) */}
        <div className={`rounded-2xl border p-3.5 ${surface}`}>
          <div className="flex items-center justify-between text-xs">
            <span className={mutedText}>NVIDIA RTX 2050</span>
            <span className="font-mono-num text-[11px]" style={{ color: accentColor }}>
              {metrics.gpuTempC}°C
            </span>
          </div>
          <div className="font-mono-num mt-1.5 text-2xl font-semibold tracking-tight">
            {metrics.gpuPercent.toFixed(1)}%
          </div>
          <div className={`mt-2 h-1.5 w-full overflow-hidden rounded-full ${track}`}>
            <div
              className="h-full rounded-full transition-all duration-500"
              style={{ width: `${metrics.gpuPercent}%`, backgroundColor: accentColor }}
            />
          </div>
          <div className={`font-mono-num mt-1.5 text-[10.5px] ${mutedText}`}>
            VRAM {metrics.gpuVramUsedGb.toFixed(2)} / {metrics.gpuVramTotalGb.toFixed(1)} GB · NVML
          </div>
        </div>

        {/* RAM */}
        <div className={`rounded-2xl border p-3.5 ${surface}`}>
          <div className="flex items-center justify-between text-xs">
            <span className={mutedText}>Memory (RAM)</span>
            <span className={`font-mono-num text-[11px] ${mutedText}`}>
              {metrics.ramUsedGb.toFixed(1)} / {metrics.ramTotalGb} GB
            </span>
          </div>
          <div className="font-mono-num mt-1.5 text-2xl font-semibold tracking-tight">{ramPct}%</div>
          <div className={`mt-2 h-1.5 w-full overflow-hidden rounded-full ${track}`}>
            <div
              className="h-full rounded-full transition-all duration-500"
              style={{ width: `${ramPct}%`, backgroundColor: accentColor }}
            />
          </div>
        </div>

        {/* Battery & Network */}
        <div className={`flex flex-col justify-between rounded-2xl border p-3.5 ${surface}`}>
          <div>
            <div className={`text-xs ${mutedText}`}>Power &amp; Network</div>
            <div className="font-mono-num mt-1 text-sm font-semibold">
              {metrics.batteryPercent}% {metrics.isCharging ? '· Charging' : '· On Battery'}
            </div>
          </div>

          <div className="mt-2 space-y-1 text-xs">
            <div className="flex justify-between">
              <span className={mutedText}>Download</span>
              <span className="font-mono-num font-medium" style={{ color: accentColor }}>
                {formatRate(metrics.netDownKBps)}
              </span>
            </div>
            <div className="flex justify-between">
              <span className={mutedText}>Upload</span>
              <span className="font-mono-num font-medium">{formatRate(metrics.netUpKBps)}</span>
            </div>
          </div>
        </div>
      </div>

      <div className={`font-mono-num flex items-center justify-between text-[10.5px] ${mutedText}`}>
        <span>
          Polling every {resourceSaving ? Math.max(refreshMs * 2, 4000) : refreshMs} ms
          {resourceSaving ? ' (Resource-Saving Mode)' : ''}
        </span>
        <span>CPU thermal sensor requires admin; GPU via non-admin NVML</span>
      </div>
    </div>
  );
};
