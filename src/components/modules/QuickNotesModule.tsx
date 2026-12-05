import React, { useMemo, useState } from 'react';
import { Pin, Plus, Search, Trash2 } from 'lucide-react';
import { QuickNote } from '../../types/island';

interface QuickNotesModuleProps {
  notes: QuickNote[];
  isDark: boolean;
  accentColor: string;
  onUpdateNotes: (notes: QuickNote[]) => void;
}

export const QuickNotesModule: React.FC<QuickNotesModuleProps> = ({
  notes,
  isDark,
  accentColor,
  onUpdateNotes,
}) => {
  const [search, setSearch] = useState('');
  const [selectedId, setSelectedId] = useState<string>(notes[0]?.id ?? '');
  const [savedLabel, setSavedLabel] = useState('Autosaved locally');

  const surface = isDark ? 'bg-white/[0.06] border-white/[0.11]' : 'bg-white/60 border-slate-900/[0.09]';
  const inputSurface = isDark
    ? 'bg-white/[0.07] border-white/[0.14] text-slate-100 placeholder-slate-400'
    : 'bg-white/70 border-slate-900/[0.12] text-slate-900 placeholder-slate-500';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return [...notes]
      .filter((n) => !q || n.title.toLowerCase().includes(q) || n.content.toLowerCase().includes(q))
      .sort((a, b) => Number(b.isPinned) - Number(a.isPinned));
  }, [notes, search]);

  const active = filtered.find((n) => n.id === selectedId) ?? filtered[0] ?? null;

  const createNote = () => {
    const fresh: QuickNote = {
      id: crypto.randomUUID(),
      title: 'New Note',
      content: '',
      isPinned: false,
      updatedAt: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
    };
    onUpdateNotes([fresh, ...notes]);
    setSelectedId(fresh.id);
    setSavedLabel('Created & saved locally');
  };

  const patchActive = (patch: Partial<QuickNote>) => {
    if (!active) return;
    const stamp = new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    onUpdateNotes(notes.map((n) => (n.id === active.id ? { ...n, ...patch, updatedAt: stamp } : n)));
    setSavedLabel(`Saved ${stamp}`);
  };

  const deleteActive = () => {
    if (!active) return;
    const remaining = notes.filter((n) => n.id !== active.id);
    onUpdateNotes(remaining);
    setSelectedId(remaining[0]?.id ?? '');
  };

  return (
    <div className="grid h-full grid-cols-[175px_1fr] gap-2.5">
      {/* Left Note List */}
      <div className="flex min-h-0 flex-col gap-2">
        <div className="flex items-center gap-1.5">
          <div className="relative flex-1">
            <Search className={`pointer-events-none absolute top-1/2 left-2 h-3.5 w-3.5 -translate-y-1/2 ${mutedText}`} />
            <input
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Search..."
              className={`w-full rounded-xl border py-1.5 pr-2 pl-7 text-xs focus:outline-none ${inputSurface}`}
            />
          </div>
          <button
            onClick={createNote}
            title="New Note"
            className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl border"
            style={{ backgroundColor: `${accentColor}2C`, borderColor: `${accentColor}88` }}
          >
            <Plus className="h-4 w-4" />
          </button>
        </div>

        <div className="glass-scroll min-h-0 flex-1 space-y-1.5 overflow-y-auto pr-0.5">
          {filtered.map((n) => {
            const selected = active?.id === n.id;
            return (
              <button
                key={n.id}
                onClick={() => setSelectedId(n.id)}
                className={`w-full rounded-xl border px-2.5 py-2 text-left transition ${surface}`}
                style={selected ? { borderColor: accentColor, backgroundColor: `${accentColor}20` } : undefined}
              >
                <div className="flex items-center justify-between gap-1">
                  <span className="truncate text-xs font-semibold">{n.title || 'Untitled'}</span>
                  {n.isPinned && <Pin className="h-3 w-3 shrink-0" style={{ color: accentColor }} />}
                </div>
                <div className={`font-mono-num mt-0.5 text-[10px] ${mutedText}`}>{n.updatedAt}</div>
              </button>
            );
          })}
        </div>
      </div>

      {/* Right Editor */}
      <div className={`flex min-h-0 flex-col rounded-2xl border p-3 ${surface}`}>
        {active ? (
          <>
            <div className="mb-2 flex items-center gap-1.5">
              <input
                value={active.title}
                onChange={(e) => patchActive({ title: e.target.value })}
                className={`flex-1 rounded-lg border px-2.5 py-1 text-xs font-semibold focus:outline-none ${inputSurface}`}
              />
              <button
                onClick={() => patchActive({ isPinned: !active.isPinned })}
                title="Pin / Unpin note"
                className={`rounded-lg border p-1.5 ${surface}`}
              >
                <Pin className="h-3.5 w-3.5" style={active.isPinned ? { color: accentColor } : undefined} />
              </button>
              <button
                onClick={deleteActive}
                title="Delete note"
                className={`rounded-lg border p-1.5 text-red-400 ${surface}`}
              >
                <Trash2 className="h-3.5 w-3.5" />
              </button>
            </div>

            <textarea
              value={active.content}
              onChange={(e) => patchActive({ content: e.target.value })}
              placeholder="Write a quick note... autosaves locally."
              className={`glass-scroll min-h-0 flex-1 resize-none rounded-xl border p-2.5 text-xs leading-relaxed focus:outline-none ${inputSurface}`}
            />

            <div className={`mt-1.5 text-right text-[10.5px] ${mutedText}`}>{savedLabel}</div>
          </>
        ) : (
          <div className="flex h-full flex-col items-center justify-center text-center">
            <div className="text-xs font-semibold">No notes yet</div>
            <button
              onClick={createNote}
              className="mt-2.5 rounded-xl border px-3 py-1.5 text-xs font-semibold"
              style={{ backgroundColor: `${accentColor}2C`, borderColor: `${accentColor}88` }}
            >
              + Create First Note
            </button>
          </div>
        )}
      </div>
    </div>
  );
};
