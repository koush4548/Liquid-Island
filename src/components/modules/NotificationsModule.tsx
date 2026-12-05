import React from 'react';
import { BellOff, CheckCircle2, ExternalLink, ShieldAlert, Trash2, X } from 'lucide-react';
import { NotificationEntry } from '../../types/island';

interface NotificationsModuleProps {
  notifications: NotificationEntry[];
  nativePermission: 'allowed' | 'denied';
  isDark: boolean;
  accentColor: string;
  onTogglePermission: (state: 'allowed' | 'denied') => void;
  onRemove: (id: string) => void;
  onClearAll: () => void;
  onOpenSystemPage: (label: string, uri: string) => void;
}

export const NotificationsModule: React.FC<NotificationsModuleProps> = ({
  notifications,
  nativePermission,
  isDark,
  accentColor,
  onTogglePermission,
  onRemove,
  onClearAll,
  onOpenSystemPage,
}) => {
  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const windowsAlerts = notifications.filter((n) => n.source === 'windows');
  const appAlerts = notifications.filter((n) => n.source === 'app');

  return (
    <div className="flex h-full flex-col gap-2.5">
      {/* Permission Status Strip */}
      <div className={`flex items-center justify-between gap-2 rounded-xl border px-3 py-2 text-xs ${surface}`}>
        <div className="flex min-w-0 items-center gap-2">
          {nativePermission === 'allowed' ? (
            <CheckCircle2 className="h-4 w-4 shrink-0 text-emerald-400" />
          ) : (
            <ShieldAlert className="h-4 w-4 shrink-0 text-amber-400" />
          )}
          <span className="truncate">
            {nativePermission === 'allowed'
              ? 'Windows UserNotificationListener active'
              : 'Notification Listener denied — enable in Windows Privacy Settings'}
          </span>
        </div>

        <div className="flex shrink-0 items-center gap-1.5">
          <button
            onClick={() => onTogglePermission(nativePermission === 'allowed' ? 'denied' : 'allowed')}
            className={`rounded-lg border px-2 py-1 text-[11px] whitespace-nowrap transition ${surface}`}
          >
            {nativePermission === 'allowed' ? 'Simulate Deny' : 'Grant Access'}
          </button>
          <button
            onClick={() => onOpenSystemPage('Notification Privacy Settings', 'ms-settings:privacy-notifications')}
            title="Open Windows Notification Settings"
            className={`rounded-lg border p-1 transition ${surface}`}
          >
            <ExternalLink className="h-3.5 w-3.5" />
          </button>
          <button
            onClick={onClearAll}
            title="Clear all notifications"
            className={`rounded-lg border p-1 transition ${surface}`}
          >
            <Trash2 className="h-3.5 w-3.5" />
          </button>
        </div>
      </div>

      {/* Separated Native vs App-Generated Lists */}
      <div className="glass-scroll min-h-0 flex-1 space-y-3 overflow-y-auto pr-0.5">
        <div>
          <div className={`mb-1.5 flex items-center justify-between text-[11px] font-medium ${mutedText}`}>
            <span>Windows Notifications</span>
            <span className="font-mono-num">{windowsAlerts.length}</span>
          </div>

          {nativePermission === 'denied' ? (
            <div className={`rounded-xl border border-amber-400/30 bg-amber-500/10 p-3 text-xs ${isDark ? 'text-amber-200' : 'text-amber-900'}`}>
              Native Windows toast capture is paused because OS access is denied. Liquid Island alerts below still work.
            </div>
          ) : windowsAlerts.length === 0 ? (
            <div className={`flex items-center gap-2 rounded-xl border p-3 text-xs ${surface} ${mutedText}`}>
              <BellOff className="h-4 w-4" />
              <span>No Windows notifications captured yet.</span>
            </div>
          ) : (
            <div className="space-y-1.5">
              {windowsAlerts.map((item) => (
                <div key={item.id} className={`flex items-start justify-between gap-2 rounded-xl border p-2.5 ${surface}`}>
                  <div className="min-w-0">
                    <div className="flex items-center gap-1.5 text-[11px]">
                      <span className="font-semibold" style={{ color: accentColor }}>
                        {item.appName}
                      </span>
                      <span className={mutedText}>·</span>
                      <span className={`font-mono-num ${mutedText}`}>{item.timestamp}</span>
                    </div>
                    <div className="mt-0.5 text-xs font-semibold">{item.title}</div>
                    <div className={`text-[11.5px] ${mutedText}`}>{item.body}</div>
                  </div>
                  <button
                    onClick={() => onRemove(item.id)}
                    className="rounded-lg p-1 opacity-70 hover:bg-white/10 hover:opacity-100"
                  >
                    <X className="h-3.5 w-3.5" />
                  </button>
                </div>
              ))}
            </div>
          )}
        </div>

        <div>
          <div className={`mb-1.5 flex items-center justify-between text-[11px] font-medium ${mutedText}`}>
            <span>Liquid Island Alerts (App-Generated)</span>
            <span className="font-mono-num">{appAlerts.length}</span>
          </div>

          {appAlerts.length === 0 ? (
            <div className={`rounded-xl border p-3 text-xs ${surface} ${mutedText}`}>
              Timer completions and launcher events appear separately here.
            </div>
          ) : (
            <div className="space-y-1.5">
              {appAlerts.map((item) => (
                <div key={item.id} className={`flex items-start justify-between gap-2 rounded-xl border p-2.5 ${surface}`}>
                  <div className="min-w-0">
                    <div className="flex items-center gap-1.5 text-[11px]">
                      <span className="font-semibold">{item.title}</span>
                      <span className={mutedText}>·</span>
                      <span className={`font-mono-num ${mutedText}`}>{item.timestamp}</span>
                    </div>
                    <div className={`mt-0.5 text-[11.5px] ${mutedText}`}>{item.body}</div>
                  </div>
                  <button
                    onClick={() => onRemove(item.id)}
                    className="rounded-lg p-1 opacity-70 hover:bg-white/10 hover:opacity-100"
                  >
                    <X className="h-3.5 w-3.5" />
                  </button>
                </div>
              ))}
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
