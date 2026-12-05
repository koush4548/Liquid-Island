using System.IO;
using System.Text.Json;
using LiquidIsland.Configuration;
using LiquidIsland.Models;

namespace LiquidIsland.Services;

public sealed class NotesService : INotesService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _storagePath = Path.Combine(AppSettings.DataDirectory, "notes.json");
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly ILogService _log;

    public NotesService(ILogService log)
    {
        _log = log;
    }

    public async Task<IReadOnlyList<QuickNoteItem>> LoadAsync(CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(_storagePath))
                return Array.Empty<QuickNoteItem>();

            string json = await File.ReadAllTextAsync(_storagePath, ct).ConfigureAwait(false);
            var list = JsonSerializer.Deserialize<List<QuickNoteItem>>(json, JsonOptions) ?? new();
            return list.OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.UpdatedAt).ToList();
        }
        catch (Exception ex)
        {
            _log.Error("Notes", "Failed loading quick notes", ex);
            return Array.Empty<QuickNoteItem>();
        }
    }

    public async Task SaveAsync(IEnumerable<QuickNoteItem> notes, CancellationToken ct = default)
    {
        var snapshot = notes.ToList();
        await _ioLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            string temp = _storagePath + ".tmp";
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
            File.Move(temp, _storagePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Error("Notes", "Failed saving quick notes", ex);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public void SaveBlocking(IEnumerable<QuickNoteItem> notes)
    {
        var snapshot = notes.ToList();
        _ioLock.Wait();
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            string temp = _storagePath + ".tmp";
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(temp, json);
            File.Move(temp, _storagePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Error("Notes", "Failed flushing quick notes on shutdown", ex);
        }
        finally
        {
            _ioLock.Release();
        }
    }
}
