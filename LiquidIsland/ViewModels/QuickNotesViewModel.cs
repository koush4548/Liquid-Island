using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class QuickNotesViewModel : ObservableObject
{
    private readonly INotesService _notesService;
    private readonly List<QuickNoteItem> _allNotes = new();
    private readonly DispatcherTimer _autosaveTimer;
    private bool _suppressEdits;
    private bool _hasUnsavedChanges;

    public ObservableCollection<QuickNoteItem> FilteredNotes { get; } = new();

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private QuickNoteItem? _selectedNote;
    [ObservableProperty] private string _editorTitle = string.Empty;
    [ObservableProperty] private string _editorContent = string.Empty;
    [ObservableProperty] private string _saveIndicator = "Saved locally";

    public QuickNotesViewModel(INotesService notesService)
    {
        _notesService = notesService;
        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        _autosaveTimer.Tick += async (_, _) =>
        {
            _autosaveTimer.Stop();
            await _notesService.SaveAsync(_allNotes);
            _hasUnsavedChanges = false;
            SaveIndicator = $"Saved {DateTime.Now:HH:mm:ss}";
        };
    }

    partial void OnSearchQueryChanged(string value) => RefreshList();

    partial void OnSelectedNoteChanged(QuickNoteItem? value)
    {
        _suppressEdits = true;
        EditorTitle = value?.Title ?? string.Empty;
        EditorContent = value?.Content ?? string.Empty;
        _suppressEdits = false;
    }

    partial void OnEditorTitleChanged(string value)
    {
        if (_suppressEdits || SelectedNote is null) return;
        SelectedNote.Title = string.IsNullOrWhiteSpace(value) ? "Untitled Note" : value;
        SelectedNote.UpdatedAt = DateTimeOffset.Now;
        ScheduleAutosave();
    }

    partial void OnEditorContentChanged(string value)
    {
        if (_suppressEdits || SelectedNote is null) return;
        SelectedNote.Content = value;
        SelectedNote.UpdatedAt = DateTimeOffset.Now;
        ScheduleAutosave();
    }

    public async Task LoadAsync()
    {
        var loaded = await _notesService.LoadAsync();
        _allNotes.Clear();
        _allNotes.AddRange(loaded);
        RefreshList();
        SelectedNote = FilteredNotes.FirstOrDefault();
    }

    /// <summary>
    /// Synchronously flushes any pending debounced note edits before process shutdown so no keystrokes are lost.
    /// </summary>
    public void FlushPendingSave()
    {
        if (_autosaveTimer.IsEnabled || _hasUnsavedChanges)
        {
            _autosaveTimer.Stop();
            _notesService.SaveBlocking(_allNotes);
            _hasUnsavedChanges = false;
            SaveIndicator = $"Saved {DateTime.Now:HH:mm:ss}";
        }
    }

    [RelayCommand]
    private void CreateNote()
    {
        var note = new QuickNoteItem
        {
            Title = "New Note",
            Content = string.Empty,
            UpdatedAt = DateTimeOffset.Now
        };
        _allNotes.Insert(0, note);
        RefreshList();
        SelectedNote = note;
        ScheduleAutosave();
    }

    [RelayCommand]
    private void TogglePin(QuickNoteItem? note)
    {
        var target = note ?? SelectedNote;
        if (target is null) return;
        target.IsPinned = !target.IsPinned;
        RefreshList();
        SelectedNote = target;
        ScheduleAutosave();
    }

    [RelayCommand]
    private void DeleteNote(QuickNoteItem? note)
    {
        var target = note ?? SelectedNote;
        if (target is null) return;
        _allNotes.Remove(target);
        RefreshList();
        SelectedNote = FilteredNotes.FirstOrDefault();
        ScheduleAutosave();
    }

    private void ScheduleAutosave()
    {
        _hasUnsavedChanges = true;
        SaveIndicator = "Saving...";
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    private void RefreshList()
    {
        string q = SearchQuery.Trim();
        var ordered = _allNotes
            .Where(n => string.IsNullOrEmpty(q) ||
                        n.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        n.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.UpdatedAt);

        FilteredNotes.Clear();
        foreach (var n in ordered)
            FilteredNotes.Add(n);
    }
}
