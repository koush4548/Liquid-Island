import React, { useMemo, useState } from 'react';
import {
  AlertTriangle,
  ArrowLeft,
  ArrowRight,
  Compass,
  FolderOpen,
  Pencil,
  Pin,
  Plus,
  Search,
  Trash2,
  Upload,
  X,
} from 'lucide-react';
import { motion } from 'motion/react';
import { DiscoveredApp, LauncherApp } from '../../types/island';

const DISCOVERABLE_WINDOWS_APPS: DiscoveredApp[] = [
  {
    name: 'Visual Studio Code',
    targetPath: 'C:\\Users\\User\\AppData\\Local\\Programs\\Microsoft VS Code\\Code.exe',
    workingDir: 'C:\\Users\\User\\Projects',
    category: 'Development',
    iconGlyph: 'VS',
    iconAccent: '#3B82F6',
  },
  {
    name: 'Windows Terminal',
    targetPath: 'C:\\Users\\User\\AppData\\Local\\Microsoft\\WindowsApps\\wt.exe',
    workingDir: 'C:\\Users\\User',
    category: 'Development',
    iconGlyph: 'WT',
    iconAccent: '#64748B',
  },
  {
    name: 'Google Chrome',
    targetPath: 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    workingDir: 'C:\\Program Files\\Google\\Chrome\\Application',
    category: 'Browser',
    iconGlyph: 'CH',
    iconAccent: '#38BDF8',
  },
  {
    name: 'Spotify',
    targetPath: 'C:\\Users\\User\\AppData\\Roaming\\Spotify\\Spotify.exe',
    workingDir: 'C:\\Users\\User\\AppData\\Roaming\\Spotify',
    category: 'Media',
    iconGlyph: 'SP',
    iconAccent: '#10B981',
  },
  {
    name: 'Blender 4.2',
    targetPath: 'C:\\Program Files\\Blender Foundation\\Blender 4.2\\blender.exe',
    workingDir: 'C:\\Program Files\\Blender Foundation\\Blender 4.2',
    category: 'Creative',
    iconGlyph: 'BL',
    iconAccent: '#F59E0B',
  },
  {
    name: 'Obsidian',
    targetPath: 'C:\\Users\\User\\AppData\\Local\\Programs\\Obsidian\\Obsidian.exe',
    workingDir: 'C:\\Users\\User\\Documents\\Vault',
    category: 'Productivity',
    iconGlyph: 'OB',
    iconAccent: '#818CF8',
  },
  {
    name: 'PowerShell Script Utility',
    targetPath: 'C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe',
    workingDir: 'C:\\Users\\User',
    category: 'Utilities',
    iconGlyph: 'PS',
    iconAccent: '#60A5FA',
    isScriptHost: true,
  },
];

interface LauncherModuleProps {
  apps: LauncherApp[];
  isDark: boolean;
  accentColor: string;
  onUpdateApps: (apps: LauncherApp[]) => void;
  onLaunchApp: (app: LauncherApp) => void;
}

export const LauncherModule: React.FC<LauncherModuleProps> = ({
  apps,
  isDark,
  accentColor,
  onUpdateApps,
  onLaunchApp,
}) => {
  const [search, setSearch] = useState('');
  const [selectedCategory, setSelectedCategory] = useState('All');
  const [showDiscovery, setShowDiscovery] = useState(false);
  const [discoverySearch, setDiscoverySearch] = useState('');
  const [editingApp, setEditingApp] = useState<LauncherApp | null>(null);
  const [isNewEditor, setIsNewEditor] = useState(false);
  const [status, setStatus] = useState<{ text: string; isError?: boolean } | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<LauncherApp | null>(null);

  const categories = useMemo(() => {
    const set = new Set<string>(['All']);
    apps.forEach((a) => set.add(a.category || 'General'));
    return Array.from(set);
  }, [apps]);

  const filteredApps = useMemo(() => {
    const q = search.trim().toLowerCase();
    return [...apps]
      .filter((a) => selectedCategory === 'All' || a.category === selectedCategory)
      .filter((a) => !q || a.name.toLowerCase().includes(q) || a.category.toLowerCase().includes(q))
      .sort((a, b) => Number(b.isPinned) - Number(a.isPinned));
  }, [apps, search, selectedCategory]);

  const filteredDiscovery = useMemo(() => {
    const q = discoverySearch.trim().toLowerCase();
    return DISCOVERABLE_WINDOWS_APPS.filter(
      (a) => !q || a.name.toLowerCase().includes(q) || a.category.toLowerCase().includes(q)
    );
  }, [discoverySearch]);

  const cardSurface = isDark
    ? 'bg-white/[0.06] border-white/[0.11] hover:bg-white/[0.11]'
    : 'bg-white/60 border-slate-900/[0.09] hover:bg-white/85';
  const inputSurface = isDark
    ? 'bg-white/[0.07] border-white/[0.14] text-slate-100 placeholder-slate-400'
    : 'bg-white/70 border-slate-900/[0.12] text-slate-900 placeholder-slate-500';
  const mutedText = isDark ? 'text-slate-400' : 'text-slate-600';

  const openAddManual = () => {
    setShowDiscovery(false);
    setIsNewEditor(true);
    setEditingApp({
      id: crypto.randomUUID(),
      name: '',
      targetPath: 'C:\\Program Files\\My App\\App.exe',
      arguments: '',
      workingDir: 'C:\\Program Files\\My App',
      category: 'General',
      iconGlyph: 'AP',
      iconAccent: accentColor,
      isPinned: false,
      singleInstance: true,
      isValid: true,
    });
  };

  const handleAddDiscovered = (item: DiscoveredApp) => {
    const created: LauncherApp = {
      id: crypto.randomUUID(),
      name: item.name,
      targetPath: item.targetPath,
      arguments: '',
      workingDir: item.workingDir,
      category: item.category,
      iconGlyph: item.iconGlyph,
      iconAccent: item.iconAccent,
      isPinned: false,
      singleInstance: true,
      isValid: true,
      isScriptHost: item.isScriptHost,
    };
    onUpdateApps([...apps, created]);
    setStatus({ text: `Added "${item.name}" to your launcher.` });
  };

  const handleSaveEdit = () => {
    if (!editingApp) return;
    const trimmedName = editingApp.name.trim();
    const trimmedPath = editingApp.targetPath.trim();
    if (!trimmedName || !trimmedPath) {
      setStatus({ text: 'App name and executable path (.exe or .lnk) are required.', isError: true });
      return;
    }

    const lower = trimmedPath.toLowerCase();
    const validExt = lower.endsWith('.exe') || lower.endsWith('.lnk');
    const isScriptHost =
      /(cmd|powershell|pwsh|wscript|cscript|mshta)\.exe$/i.test(trimmedPath);
    const cleaned: LauncherApp = {
      ...editingApp,
      name: trimmedName,
      targetPath: trimmedPath,
      category: editingApp.category.trim() || 'General',
      iconGlyph: (trimmedName.slice(0, 2) || 'AP').toUpperCase(),
      isValid: validExt && !lower.includes('missing'),
      isScriptHost,
    };

    if (isNewEditor) {
      onUpdateApps([...apps, cleaned]);
      setStatus({ text: `Added "${cleaned.name}".` });
    } else {
      onUpdateApps(apps.map((a) => (a.id === cleaned.id ? cleaned : a)));
      setStatus({ text: `Updated "${cleaned.name}".` });
    }
    setEditingApp(null);
    setIsNewEditor(false);
  };

  const handleIconUpload = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !editingApp) return;
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === 'string') {
        setEditingApp({ ...editingApp, customIconDataUrl: reader.result });
      }
    };
    reader.readAsDataURL(file);
  };

  const attemptLaunch = (app: LauncherApp) => {
    if (!app.isValid) {
      setStatus({ text: `Target path not found or invalid: ${app.targetPath}`, isError: true });
      return;
    }
    if (app.isScriptHost) {
      setPendingConfirm(app);
      return;
    }
    onLaunchApp(app);
    setStatus({ text: `Launched "${app.name}"${app.singleInstance ? ' (single-instance focus)' : ''}.` });
  };

  const moveOrder = (id: string, dir: -1 | 1) => {
    const idx = apps.findIndex((a) => a.id === id);
    const next = idx + dir;
    if (idx < 0 || next < 0 || next >= apps.length) return;
    const copy = [...apps];
    [copy[idx], copy[next]] = [copy[next], copy[idx]];
    onUpdateApps(copy);
  };

  return (
    <div className="flex h-full flex-col gap-2.5">
      {/* Toolbar */}
      <div className="flex items-center gap-2">
        <div className="relative flex-1">
          <Search className={`pointer-events-none absolute top-1/2 left-2.5 h-3.5 w-3.5 -translate-y-1/2 ${mutedText}`} />
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search your apps..."
            className={`w-full rounded-xl border py-1.5 pr-3 pl-8 text-xs focus:outline-none ${inputSurface}`}
          />
        </div>

        <select
          value={selectedCategory}
          onChange={(e) => setSelectedCategory(e.target.value)}
          className={`rounded-xl border px-2.5 py-1.5 text-xs focus:outline-none ${inputSurface}`}
        >
          {categories.map((c) => (
            <option key={c} value={c} className="bg-slate-900 text-slate-100">
              {c}
            </option>
          ))}
        </select>

        <button
          onClick={openAddManual}
          className="flex shrink-0 items-center gap-1 rounded-xl border px-2.5 py-1.5 text-xs font-medium whitespace-nowrap transition active:scale-95"
          style={{ backgroundColor: `${accentColor}28`, borderColor: `${accentColor}88` }}
        >
          <Plus className="h-3.5 w-3.5" /> Add App
        </button>

        <button
          onClick={() => {
            setEditingApp(null);
            setShowDiscovery((v) => !v);
          }}
          className={`flex shrink-0 items-center gap-1 rounded-xl border px-2.5 py-1.5 text-xs font-medium whitespace-nowrap transition active:scale-95 ${cardSurface}`}
        >
          <Compass className="h-3.5 w-3.5" /> Discover
        </button>
      </div>

      {/* Script Host Security Confirmation */}
      {pendingConfirm && (
        <div className="flex items-center justify-between gap-3 rounded-xl border border-amber-400/50 bg-amber-500/10 px-3 py-2 text-xs">
          <div className="flex items-center gap-2">
            <AlertTriangle className="h-4 w-4 shrink-0 text-amber-400" />
            <span>
              <strong>{pendingConfirm.name}</strong> targets a Windows script host. Confirm launch?
            </span>
          </div>
          <div className="flex shrink-0 items-center gap-1.5">
            <button
              onClick={() => {
                onLaunchApp(pendingConfirm);
                setStatus({ text: `Confirmed and launched "${pendingConfirm.name}".` });
                setPendingConfirm(null);
              }}
              className="rounded-lg bg-amber-400/25 px-2.5 py-1 text-[11px] font-semibold hover:bg-amber-400/35"
            >
              Run Anyway
            </button>
            <button
              onClick={() => setPendingConfirm(null)}
              className={`rounded-lg border px-2 py-1 text-[11px] ${cardSurface}`}
            >
              Cancel
            </button>
          </div>
        </div>
      )}

      {/* Main Content Area */}
      <div className="glass-scroll min-h-0 flex-1 overflow-y-auto pr-0.5">
        {editingApp ? (
          <div className={`space-y-2.5 rounded-2xl border p-3 ${isDark ? 'border-white/10 bg-white/[0.04]' : 'border-slate-900/10 bg-white/50'}`}>
            <div className="flex items-center justify-between">
              <span className="text-xs font-semibold">{isNewEditor ? 'Add Custom Application' : 'Edit Launcher App'}</span>
              <button onClick={() => setEditingApp(null)} className="rounded-lg p-1 hover:bg-white/10">
                <X className="h-3.5 w-3.5" />
              </button>
            </div>

            <div className="grid grid-cols-2 gap-2">
              <div>
                <label className={`mb-1 block text-[11px] ${mutedText}`}>Display Name</label>
                <input
                  value={editingApp.name}
                  onChange={(e) => setEditingApp({ ...editingApp, name: e.target.value })}
                  placeholder="e.g., Figma Desktop"
                  className={`w-full rounded-lg border px-2.5 py-1.5 text-xs ${inputSurface}`}
                />
              </div>
              <div>
                <label className={`mb-1 block text-[11px] ${mutedText}`}>Category</label>
                <input
                  value={editingApp.category}
                  onChange={(e) => setEditingApp({ ...editingApp, category: e.target.value })}
                  placeholder="General"
                  className={`w-full rounded-lg border px-2.5 py-1.5 text-xs ${inputSurface}`}
                />
              </div>
            </div>

            <div>
              <label className={`mb-1 block text-[11px] ${mutedText}`}>Executable / Shortcut Path (.exe or .lnk)</label>
              <input
                value={editingApp.targetPath}
                onChange={(e) => setEditingApp({ ...editingApp, targetPath: e.target.value })}
                className={`font-mono-num w-full rounded-lg border px-2.5 py-1.5 text-[11px] ${inputSurface}`}
              />
            </div>

            <div className="grid grid-cols-2 gap-2">
              <div>
                <label className={`mb-1 block text-[11px] ${mutedText}`}>Arguments (optional)</label>
                <input
                  value={editingApp.arguments}
                  onChange={(e) => setEditingApp({ ...editingApp, arguments: e.target.value })}
                  placeholder="--new-window"
                  className={`font-mono-num w-full rounded-lg border px-2.5 py-1.5 text-[11px] ${inputSurface}`}
                />
              </div>
              <div>
                <label className={`mb-1 block text-[11px] ${mutedText}`}>Custom Icon Image</label>
                <label className={`flex cursor-pointer items-center justify-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-xs ${cardSurface}`}>
                  <Upload className="h-3.5 w-3.5" />
                  <span>{editingApp.customIconDataUrl ? 'Icon Loaded' : 'Pick PNG / ICO'}</span>
                  <input type="file" accept="image/*" onChange={handleIconUpload} className="hidden" />
                </label>
              </div>
            </div>

            <div className="flex items-center justify-between pt-1">
              <label className="flex items-center gap-2 text-xs">
                <input
                  type="checkbox"
                  checked={editingApp.singleInstance}
                  onChange={(e) => setEditingApp({ ...editingApp, singleInstance: e.target.checked })}
                />
                <span>Single-instance focus</span>
              </label>

              <div className="flex items-center gap-2">
                <button
                  onClick={() => setEditingApp(null)}
                  className={`rounded-lg border px-3 py-1.5 text-xs ${cardSurface}`}
                >
                  Cancel
                </button>
                <button
                  onClick={handleSaveEdit}
                  className="rounded-lg border px-3 py-1.5 text-xs font-semibold"
                  style={{ backgroundColor: `${accentColor}30`, borderColor: `${accentColor}99` }}
                >
                  Save App
                </button>
              </div>
            </div>
          </div>
        ) : showDiscovery ? (
          <div className="space-y-2">
            <div className="flex items-center justify-between gap-2">
              <input
                value={discoverySearch}
                onChange={(e) => setDiscoverySearch(e.target.value)}
                placeholder="Filter Windows Start Menu apps..."
                className={`flex-1 rounded-xl border px-2.5 py-1.5 text-xs ${inputSurface}`}
              />
              <button
                onClick={() => setShowDiscovery(false)}
                className={`rounded-xl border px-3 py-1.5 text-xs font-medium ${cardSurface}`}
              >
                Done
              </button>
            </div>

            <div className="space-y-1.5">
              {filteredDiscovery.map((item) => {
                const alreadyAdded = apps.some((a) => a.targetPath === item.targetPath);
                return (
                  <div
                    key={item.targetPath}
                    className={`flex items-center justify-between gap-3 rounded-xl border px-3 py-2 ${cardSurface}`}
                  >
                    <div className="flex min-w-0 items-center gap-2.5">
                      <div
                        className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg text-[11px] font-bold text-white"
                        style={{ backgroundColor: item.iconAccent }}
                      >
                        {item.iconGlyph}
                      </div>
                      <div className="min-w-0">
                        <div className="truncate text-xs font-semibold">{item.name}</div>
                        <div className={`truncate text-[10.5px] ${mutedText}`}>
                          {item.category} · {item.targetPath}
                        </div>
                      </div>
                    </div>
                    <button
                      disabled={alreadyAdded}
                      onClick={() => handleAddDiscovered(item)}
                      className={`shrink-0 rounded-lg border px-2.5 py-1 text-[11px] font-medium whitespace-nowrap transition ${
                        alreadyAdded ? 'opacity-45' : ''
                      }`}
                      style={{ backgroundColor: `${accentColor}26`, borderColor: `${accentColor}80` }}
                    >
                      {alreadyAdded ? 'Added' : 'Add'}
                    </button>
                  </div>
                );
              })}
            </div>
          </div>
        ) : filteredApps.length === 0 ? (
          <div className="flex h-full flex-col items-center justify-center px-6 text-center">
            <FolderOpen className={`mb-2.5 h-8 w-8 ${mutedText}`} />
            <div className="text-sm font-semibold">
              {apps.length === 0 ? 'Your custom launcher is empty' : 'No matching apps'}
            </div>
            <p className={`mt-1 max-w-xs text-xs ${mutedText}`}>
              {apps.length === 0
                ? 'No hardcoded apps are forced on you. Pick any .exe/.lnk file or browse installed Start Menu apps.'
                : 'Adjust your search query or category filter.'}
            </p>
            {apps.length === 0 && (
              <div className="mt-4 flex items-center gap-2">
                <button
                  onClick={openAddManual}
                  className="rounded-xl border px-3.5 py-1.5 text-xs font-semibold transition active:scale-95"
                  style={{ backgroundColor: `${accentColor}2E`, borderColor: `${accentColor}90` }}
                >
                  + Add Custom .exe / .lnk
                </button>
                <button
                  onClick={() => setShowDiscovery(true)}
                  className={`rounded-xl border px-3.5 py-1.5 text-xs font-medium transition active:scale-95 ${cardSurface}`}
                >
                  Discover Installed Apps
                </button>
              </div>
            )}
          </div>
        ) : (
          <div className="grid grid-cols-4 gap-2.5 pb-1">
            {filteredApps.map((app) => (
              <motion.div
                key={app.id}
                whileHover={{ scale: 1.04, y: -2 }}
                transition={{ type: 'spring', stiffness: 460, damping: 24 }}
                title={`${app.name}\n${app.targetPath}\nCategory: ${app.category}`}
                className={`group relative flex flex-col items-center rounded-2xl border p-2.5 transition-colors ${cardSurface}`}
              >
                {app.isPinned && (
                  <Pin
                    className="absolute top-2 right-2 h-3 w-3"
                    style={{ color: accentColor }}
                  />
                )}

                <button
                  onClick={() => attemptLaunch(app)}
                  className="flex w-full flex-col items-center focus:outline-none"
                >
                  <div
                    className="flex h-11 w-11 items-center justify-center overflow-hidden rounded-xl text-sm font-bold text-white shadow-sm"
                    style={{
                      background: app.customIconDataUrl
                        ? 'transparent'
                        : `linear-gradient(145deg, ${app.iconAccent}, ${app.iconAccent}AA)`,
                    }}
                  >
                    {app.customIconDataUrl ? (
                      <img
                        src={app.customIconDataUrl}
                        alt={app.name}
                        className="h-full w-full object-cover"
                      />
                    ) : (
                      app.iconGlyph
                    )}
                  </div>
                  <span className="mt-2 w-full truncate text-center text-[11.5px] font-medium">
                    {app.name}
                  </span>
                  <span className={`text-[10px] ${app.isValid ? mutedText : 'text-red-400'}`}>
                    {app.isValid ? app.category : 'Missing target'}
                  </span>
                </button>

                {/* Quick hover management strip */}
                <div className="mt-1.5 flex items-center gap-0.5 opacity-0 transition-opacity group-hover:opacity-100">
                  <button
                    onClick={() => moveOrder(app.id, -1)}
                    title="Move earlier"
                    className="rounded p-1 hover:bg-white/15"
                  >
                    <ArrowLeft className="h-3 w-3" />
                  </button>
                  <button
                    onClick={() =>
                      onUpdateApps(
                        apps.map((a) => (a.id === app.id ? { ...a, isPinned: !a.isPinned } : a))
                      )
                    }
                    title={app.isPinned ? 'Unpin' : 'Pin'}
                    className="rounded p-1 hover:bg-white/15"
                  >
                    <Pin className="h-3 w-3" />
                  </button>
                  <button
                    onClick={() => {
                      setIsNewEditor(false);
                      setEditingApp(app);
                    }}
                    title="Edit app"
                    className="rounded p-1 hover:bg-white/15"
                  >
                    <Pencil className="h-3 w-3" />
                  </button>
                  <button
                    onClick={() => moveOrder(app.id, 1)}
                    title="Move later"
                    className="rounded p-1 hover:bg-white/15"
                  >
                    <ArrowRight className="h-3 w-3" />
                  </button>
                  <button
                    onClick={() => {
                      onUpdateApps(apps.filter((a) => a.id !== app.id));
                      setStatus({ text: `Removed "${app.name}".` });
                    }}
                    title="Remove app"
                    className="rounded p-1 text-red-400 hover:bg-red-500/20"
                  >
                    <Trash2 className="h-3 w-3" />
                  </button>
                </div>
              </motion.div>
            ))}
          </div>
        )}
      </div>

      {/* Footer status */}
      {status && (
        <div className={`truncate text-[11px] ${status.isError ? 'text-red-400' : mutedText}`}>
          {status.text}
        </div>
      )}
    </div>
  );
};
