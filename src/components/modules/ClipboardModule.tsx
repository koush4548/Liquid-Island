import React, { useMemo, useState } from 'react';
import { Copy, Pin, Plus, Search, ShieldCheck, Trash2 } from 'lucide-react';
import { ClipboardItem } from '../../types/island';
import { detectSensitiveReason } from '../../utils/sensitiveFilter';

interface ClipboardModuleProps {
  items: ClipboardItem[];
  monitoring: boolean;
  ignoreSensitive: boolean;
  maxItems: number;
  isDark: boolean;
  accentColor: string;
  onToggleMonitoring: () => void;
  onCaptureText: (text: string) => void;
  onTogglePin: (id: string) => void;
  onDelete: (id: string) => void;
  onClearUnpinned: () => void;
  onClearAll: () => void;
}

export const ClipboardModule: React.FC<ClipboardModuleProps> = ({
  items,
  monitoring,
  ignoreSensitive,
  maxItems,
  isDark,
  accentColor,
  onToggleMonitoring,
  onCaptureText,
  onTogglePin,
  onDelete,
  onClearUnpinned,
  onClearAll,
}) => {
  const [search, setSearch] = useState('');
  const [testInput, setTestInput] = useState('');
  const [feedback, setFeedback] = useState('Stored locally only — zero cloud sync.');

  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const inputSurface = isDark
    ? 'bg-white/[0.07] border-white/[0.14] text-slate-100 placeholder-slate-400'
    : 'bg-white/70 border-slate-900/[0.12] text-slate-900 placeholder-slate-500';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return [...items]
      .filter((i) => !q || i.text.toLowerCase().includes(q))
      .sort((a, b) => Number(b.isPinned) - Number(a.isPinned));
  }, [items, search]);

  const handleSimulateCopy = () => {
    const text = testInput.trim();
    if (!text) return;
    if (!monitoring) {
      setFeedback('Capture is paused — enable monitoring to record clipboard entries.');
      return;
    }
    if (ignoreSensitive) {
      const reason = detectSensitiveReason(text);
      if (reason) {
        setFeedback(`Ignored sensitive content (${reason}) to protect your privacy.`);
        setTestInput('');
        return;
      }
    }
    onCaptureText(text);
    setTestInput('');
    setFeedback('Captured to local clipboard history.');
  };

  const handleCopyBack = async (text: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setFeedback('Copied back to system clipboard.');
    } catch {
      setFeedback('Copied selection ready.');
    }
  };

  return (
    <div className="flex h-full flex-col gap-2">
      {/* Search + Controls */}
      <div className="flex items-center gap-1.5">
        <div className="relative flex-1">
          <Search className={`pointer-events-none absolute top-1/2 left-2.5 h-3.5 w-3.5 -translate-y-1/2 ${mutedText}`} />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search local clipboard..."
            className={`w-full rounded-xl border py-1.5 pr-3 pl-8 text-xs focus:outline-none ${inputSurface}`}
          />
        </div>

        <button
          onClick={onToggleMonitoring}
          className="shrink-0 rounded-xl border px-2.5 py-1.5 text-[11px] font-medium whitespace-nowrap"
          style={
            monitoring
              ? { backgroundColor: `${accentColor}26`, borderColor: `${accentColor}80` }
              : undefined
          }
        >
          {monitoring ? 'Monitoring On' : 'Paused'}
        </button>

        <button
          onClick={onClearUnpinned}
          className={`shrink-0 rounded-xl border px-2 py-1.5 text-[11px] whitespace-nowrap ${surface}`}
        >
          Clear Unpinned
        </button>

        <button
          onClick={onClearAll}
          className={`shrink-0 rounded-xl border px-2 py-1.5 text-[11px] whitespace-nowrap ${surface}`}
        >
          Clear All
        </button>
      </div>

      {/* Interactive Capture / Privacy Filter Test Input */}
      <div className="flex items-center gap-1.5">
        <input
          value={testInput}
          onChange={(e) => setTestInput(e.target.value)}
          onKeyDown={(e) => e.key === 'Enter' && handleSimulateCopy()}
          placeholder="Paste or type text to test capture (try sk-test... to verify secret filter)"
          className={`flex-1 rounded-xl border px-2.5 py-1.5 text-xs focus:outline-none ${inputSurface}`}
        />
        <button
          onClick={handleSimulateCopy}
          className={`flex shrink-0 items-center gap-1 rounded-xl border px-2.5 py-1.5 text-xs font-medium ${surface}`}
        >
          <Plus className="h-3.5 w-3.5" /> Capture
        </button>
      </div>

      {/* History List */}
      <div className="glass-scroll min-h-0 flex-1 space-y-1.5 overflow-y-auto pr-0.5">
        {filtered.length === 0 ? (
          <div className={`flex h-full items-center justify-center text-center text-xs ${mutedText}`}>
            No clipboard items yet. Copy text above or press Ctrl+C inside the desktop canvas.
          </div>
        ) : (
          filtered.map((item) => (
            <div key={item.id} className={`flex items-center justify-between gap-2 rounded-xl border px-3 py-2 ${surface}`}>
              <div className="min-w-0 flex-1">
                <div className="truncate text-xs">{item.text}</div>
                <div className={`mt-0.5 flex items-center gap-1.5 text-[10px] ${mutedText}`}>
                  {item.isPinned && <span style={{ color: accentColor }}>Pinned ·</span>}
                  <span className="font-mono-num">{item.capturedAt}</span>
                </div>
              </div>

              <div className="flex shrink-0 items-center gap-1">
                <button
                  onClick={() => void handleCopyBack(item.text)}
                  title="Copy to clipboard"
                  className="rounded-lg border px-2 py-1 text-[11px] font-medium"
                  style={{ backgroundColor: `${accentColor}26`, borderColor: `${accentColor}70` }}
                >
                  <Copy className="h-3 w-3" />
                </button>
                <button
                  onClick={() => onTogglePin(item.id)}
                  title={item.isPinned ? 'Unpin' : 'Pin'}
                  className={`rounded-lg border p-1 ${surface}`}
                >
                  <Pin className="h-3 w-3" style={item.isPinned ? { color: accentColor } : undefined} />
                </button>
                <button
                  onClick={() => onDelete(item.id)}
                  title="Delete entry"
                  className={`rounded-lg border p-1 text-red-400 ${surface}`}
                >
                  <Trash2 className="h-3 w-3" />
                </button>
              </div>
            </div>
          ))
        )}
      </div>

      {/* Privacy & Limit Footer */}
      <div className={`flex items-center justify-between text-[10.5px] ${mutedText}`}>
        <span className="flex items-center gap-1 truncate">
          <ShieldCheck className="h-3.5 w-3.5 shrink-0 text-emerald-400" />
          <span className="truncate">{feedback}</span>
        </span>
        <span className="font-mono-num shrink-0">
          {items.length} / {maxItems}
        </span>
      </div>
    </div>
  );
};
