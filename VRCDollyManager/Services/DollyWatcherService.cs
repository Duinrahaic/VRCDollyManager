using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VRCDollyManager.Data;
using VRCDollyManager.Extensions;
using VRCDollyManager.Models;

namespace VRCDollyManager.Services;

/// <summary>
/// Service that watches the VRChat DollyManager CameraPaths folder,
/// synchronizes dolly JSON files with the database, and raises events when
/// dollies are added, updated, or removed.
/// </summary>
public class DollyFileWatcherService : IDisposable
{
    private readonly IDbContextFactory<DollyDbContext> _dbContextFactory;
    private readonly ILogger<DollyFileWatcherService> _logger;
    private FileSystemWatcher? _fileWatcher;
    private bool _disposed = false;

    // Held by anything that changes the camera path folder or the database, so none of it sees the other half done.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public event EventHandler<DollyChangedEventArgs>? DollyChanged;

    public DollyFileWatcherService(
        ILogger<DollyFileWatcherService> logger,
        IDbContextFactory<DollyDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
        _logger = logger;

        Task.Run(async () =>
        {
            await Setup();
        });
    }



    private async Task Setup()
    {
        _logger.LogInformation("Starting DollyFileWatcherService...");

        // Ensure DollyManager folder exists
        if (DollyManagerFilePaths.TryCreateFolder(DollyManagerFilePaths.GetDollyManagerFolder(), out _))
            _logger.LogInformation("Ensured DollyManager folder exists at {Path}", DollyManagerFilePaths.GetDollyManagerFolder());
        else
            _logger.LogWarning("Failed to ensure DollyManager folder exists at {Path}", DollyManagerFilePaths.GetDollyManagerFolder());

        // Ensure CameraPaths folder exists
        if (DollyManagerFilePaths.TryCreateFolder(DollyManagerFilePaths.GetCameraPathsFolder(), out _))
            _logger.LogInformation("Ensured CameraPaths folder exists at {Path}", DollyManagerFilePaths.GetCameraPathsFolder());
        else
            _logger.LogWarning("Failed to ensure CameraPaths folder exists at {Path}", DollyManagerFilePaths.GetCameraPathsFolder());




        // Ensure database is created
        await using (var context = await _dbContextFactory.CreateDbContextAsync())
        {
            await context.Database.EnsureCreatedAsync();
        }
        _logger.LogInformation("Database ensured/created at {Path}", DollyManagerFilePaths.GetDatabaseFilePath());




        // Setup file watcher
        _fileWatcher = new FileSystemWatcher(DollyManagerFilePaths.GetCameraPathsFolder(), "*.json")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            EnableRaisingEvents = true
        };

        _fileWatcher.Created += OnFileChanged;
        _fileWatcher.Changed += OnFileChanged;
        _fileWatcher.Deleted += OnFileDeleted;

        _logger.LogInformation("Started watching CameraPaths folder: {Path}", DollyManagerFilePaths.GetCameraPathsFolder());




        // Initial sync
        _ = SyncFileSystemWithDatabaseAsync();
        LoadExistingFiles();
    }


    private void LoadExistingFiles()
    {
        foreach (var file in Directory.GetFiles(DollyManagerFilePaths.GetCameraPathsFolder(), "*.json")) IndexFile(file).ConfigureAwait(true);
    }


    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (e.ChangeType == WatcherChangeTypes.Created || e.ChangeType == WatcherChangeTypes.Changed)
            _ = IndexFile(e.FullPath);
    }

    private void OnFileDeleted(object sender, FileSystemEventArgs e)
    {
        try
        {
            RemoveDollyAsync(Path.GetFileName(e.FullPath), deleteFile: false).Wait();
        }
        catch
        {
            // _ignore
        }
    }

    private async Task IndexFile(string filePath)
    {
        try
        {
            await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
            var fileName = Path.GetFileName(filePath);
            var exists = await dbContext.Dollies.AnyAsync(d => d.Name == fileName);

            if (await TryAddDollyAsync(new Models.Dolly { Name = fileName }))
                OnDollyChanged(new DollyChangedEventArgs(fileName,
                    exists ? DollyChangeType.Updated : DollyChangeType.Added));
        }
        catch (Exception ex)
        {
            _logger.LogError($"Failed to process {filePath}: {ex.Message}");
        }
    }

    public async Task<bool> TryAddDollyAsync(Models.Dolly dolly)
    {
        bool added;
        await _gate.WaitAsync();
        try
        {
            added = await AddEntryAsync(dolly);
        }
        finally
        {
            _gate.Release();
        }

        if (added)
            OnDollyChanged(new DollyChangedEventArgs(dolly.Name, DollyChangeType.Added));
        return added;
    }

    public async Task<List<Dolly>> GetAllDolliesAsync()
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        return await dbContext.Dollies.ToListAsync();
    }

    public async Task<Dolly?> GetDollyByNameAsync(string name)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        return await dbContext.Dollies.FirstOrDefaultAsync(d => d.Name == name);
    }

    // Call with the gate held.
    private async Task<bool> AddEntryAsync(Dolly dolly)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        if (await dbContext.Dollies.AnyAsync(d => d.Name == dolly.Name))
            return false;

        dbContext.Dollies.Add(dolly);
        await dbContext.SaveChangesAsync();
        return true;
    }

    public async Task ImportDollyFile(Dolly dolly)
    {
        if (dolly == null || string.IsNullOrWhiteSpace(dolly.Name))
            throw new ArgumentException("Dolly data is invalid.");

        string folderPath = DollyManagerFilePaths.GetCameraPathsFolder();
        string filePath = Path.Combine(folderPath, dolly.Name);
        bool imported = false;

        await _gate.WaitAsync();
        try
        {
            await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

            // A taken name gets the first free number: "shot.json", "shot (2).json", "shot (3).json".
            string baseName = Path.GetFileNameWithoutExtension(dolly.Name);
            string suffix = string.Empty;
            dolly.Name = $"{baseName}.json";
            for (var copy = 2;
                 File.Exists(Path.Combine(folderPath, dolly.Name)) ||
                 await dbContext.Dollies.AnyAsync(d => d.Name == dolly.Name);
                 copy++)
            {
                suffix = $" ({copy})";
                dolly.Name = $"{baseName}{suffix}.json";
            }

            // The list shows the alias in place of the name, so a copy that shares one needs the number there too.
            if (!string.IsNullOrEmpty(dolly.Alias) && await dbContext.Dollies.AnyAsync(d => d.Alias == dolly.Alias))
                dolly.Alias += suffix;

            // Serialize keyframes
            var data = JsonSerializer.Serialize(dolly.KeyFrames, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            // Write the file before its entry, because an entry without a file is removed as orphaned.
            filePath = Path.Combine(folderPath, dolly.Name);
            await using (var writer = new StreamWriter(new FileStream(filePath, FileMode.CreateNew)))
            {
                await writer.WriteAsync(data);
            }

            dbContext.Dollies.Add(dolly);
            await dbContext.SaveChangesAsync();
            imported = true;
        }
        catch (Exception ex)
        {
            _logger.LogError($"Failed to write file {filePath}: {ex.Message}");
            throw;
        }
        finally
        {
            _gate.Release();
        }

        if (imported)
            OnDollyChanged(new DollyChangedEventArgs(dolly.Name, DollyChangeType.Added));
    }

    public async Task UpdateDollyAsync(Models.Dolly dolly)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var existingDolly = await dbContext.Dollies.FirstOrDefaultAsync(d => d.Name == dolly.Name);
        if (existingDolly != null)
        {
            existingDolly.Alias = dolly.Alias;
            existingDolly.Tags = dolly.Tags;
            await dbContext.SaveChangesAsync();
            OnDollyChanged(new DollyChangedEventArgs(dolly.Name, DollyChangeType.Updated));
        }
    }

    /// <summary>Permanently deletes a dolly, including its camera path file.</summary>
    public Task DeleteDollyAsync(string fileName) => RemoveDollyAsync(fileName, deleteFile: true);

    private async Task RemoveDollyAsync(string fileName, bool deleteFile)
    {
        bool removed;
        await _gate.WaitAsync();
        try
        {
            if (deleteFile)
                RemoveDollyFile(fileName);
            removed = await RemoveEntryAsync(fileName);
        }
        finally
        {
            _gate.Release();
        }

        if (removed)
            OnDollyChanged(new DollyChangedEventArgs(fileName, deleteFile ? DollyChangeType.Deleted : DollyChangeType.Removed));
    }

    // Call with the gate held. Never touches the file: it may be back by now, or differ only in letter case.
    private async Task<bool> RemoveEntryAsync(string fileName)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dolly = await dbContext.Dollies.FirstOrDefaultAsync(d => d.Name == fileName);
        if (dolly == null)
            return false;

        dbContext.Dollies.Remove(dolly);
        await dbContext.SaveChangesAsync();
        return true;
    }

    private void RemoveDollyFile(string fileName)
    {
        var filePath = Path.Combine(DollyManagerFilePaths.GetCameraPathsFolder(), fileName);
        if (File.Exists(filePath))
            try
            {
                File.Delete(filePath);
                _logger.LogInformation($"Deleted file: {filePath}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to delete file {filePath}: {ex.Message}");
            }
    }

    public async Task SyncFileSystemWithDatabaseAsync()
    {
        var changes = new List<DollyChangedEventArgs>();
        await _gate.WaitAsync();
        try
        {
            await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
            string watchPath = DollyManagerFilePaths.GetCameraPathsFolder();

            var existingFiles = Directory.GetFiles(watchPath, "*.json").Select(Path.GetFileName).ToHashSet();
            var existingDollies = await dbContext.Dollies.ToDictionaryAsync(d => d.Name);

            foreach (var file in existingFiles)
                if (!existingDollies.ContainsKey(file))
                {
                    _logger.LogInformation($"Adding missing file to database: {file}");
                    if (await AddEntryAsync(new Models.Dolly { Name = file }))
                        changes.Add(new DollyChangedEventArgs(file, DollyChangeType.Added));
                }

            foreach (var dolly in existingDollies.Values)
                if (!existingFiles.Contains(dolly.Name))
                {
                    _logger.LogInformation($"Removing orphaned database entry: {dolly.Name}");
                    if (await RemoveEntryAsync(dolly.Name))
                        changes.Add(new DollyChangedEventArgs(dolly.Name, DollyChangeType.Removed));
                }
        }
        catch (Exception ex)
        {
            _logger.LogCritical($"Failed to sync file system with database: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        foreach (var change in changes)
            OnDollyChanged(change);

    }




    private void OnDollyChanged(DollyChangedEventArgs e)
    {
        DollyChanged?.Invoke(this, e);
    }

    public string GetVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        // Drop the "+commit" build metadata the SDK appends.
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }

    public void Dispose()
    {
        _fileWatcher.EnableRaisingEvents = false;
        Dispose(true);
        // ReSharper disable once GCSuppressFinalizeForTypeWithoutDestructor
        GC.SuppressFinalize(this);
    }



    private void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing) _fileWatcher?.Dispose();
        _disposed = true;
    }
}