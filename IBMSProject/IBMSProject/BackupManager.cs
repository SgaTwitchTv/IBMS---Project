using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace BackupManager;

public class BackupManager
{
    private readonly ConcurrentDictionary<string, List<BackupTarget>> _activeBackups = new();

    private record BackupTarget(string TargetPath, FileSystemWatcher Watcher, CancellationTokenSource Cts);

    private enum WatcherEvent { Created, Changed, Deleted }

    //The Add command
    public async Task AddBackupAsync(string sourcePath, IEnumerable<string> targetPaths)
    {
        string source = Path.GetFullPath(sourcePath);
        if (!Directory.Exists(source))
        {
            Console.WriteLine($"Source does not exist: {sourcePath}");
            return;
        }

        foreach (string rawTarget in targetPaths)
        {
            string target = Path.GetFullPath(rawTarget);

            if (IsPathInside(target, source))
            {
                Console.WriteLine($"Cannot backup into itself: {rawTarget}");
                continue;
            }

            if (_activeBackups.TryGetValue(source, out var list) && list.Any(t => string.Equals(t.TargetPath, target, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"Backup already exists: {source} → {target}");
                continue;
            }

            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            {
                Console.WriteLine($"Target not empty: {target}");
                continue;
            }

            Directory.CreateDirectory(target);

            Console.WriteLine($"Copying initial backup: {source} → {target}");
            await CopyDirectoryAsync(source, target);

            var cts = new CancellationTokenSource();
            var watcher = new FileSystemWatcher(source)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName |
                               NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite |
                               NotifyFilters.Size |
                               NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };

            watcher.Created += (_, e) => HandleEvent(e.FullPath, WatcherEvent.Created);
            watcher.Changed += (_, e) => HandleEvent(e.FullPath, WatcherEvent.Changed);
            watcher.Deleted += (_, e) => HandleEvent(e.FullPath, WatcherEvent.Deleted);
            watcher.Renamed += OnRenamed;

            void HandleEvent(string fullPath, WatcherEvent ev)
            {
                string rel = Path.GetRelativePath(source, fullPath);
                string dest = Path.Combine(target, rel);

                try
                {
                    switch (ev)
                    {
                        case WatcherEvent.Created:
                        case WatcherEvent.Changed:
                            if (File.Exists(fullPath))
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                                File.Copy(fullPath, dest, true);
                            }
                            else if (Directory.Exists(fullPath))
                            {
                                Directory.CreateDirectory(dest);
                            }
                            break;


                        case WatcherEvent.Deleted:
                            if (File.Exists(dest))
                            {
                                File.Delete(dest);
                            }
                            else if (Directory.Exists(dest))
                            {
                                Directory.Delete(dest, true);
                            }
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Sync] {rel}: {ex.Message}");
                }
            }

            void OnRenamed(object _, RenamedEventArgs e)
            {
                string oldRel = Path.GetRelativePath(source, e.OldFullPath);
                string newRel = Path.GetRelativePath(source, e.FullPath);
                string oldDest = Path.Combine(target, oldRel);
                string newDest = Path.Combine(target, newRel);

                try
                {
                    if (File.Exists(oldDest) || Directory.Exists(oldDest))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(newDest)!);
                        if (File.Exists(e.FullPath) || Directory.Exists(e.FullPath))
                        {
                            if (File.Exists(oldDest))
                            {
                                File.Move(oldDest, newDest, true);
                            }
                            else
                            {
                                Directory.Move(oldDest, newDest);
                            }
                        }
                        else
                        {
                            if (File.Exists(oldDest))
                            {
                                File.Delete(oldDest);
                            }
                            else
                            {
                                Directory.Delete(oldDest, true);
                            }
                        }
                    } 
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Rename] {oldRel} → {newRel}: {ex.Message}");
                }
                
            }

            _activeBackups.AddOrUpdate(source,
                _ => new List<BackupTarget> { new(target, watcher, cts) },
                (_, l) =>
                {
                    l.Add(new BackupTarget(target, watcher, cts));
                    return l;
                });

            Console.WriteLine($"Monitoring active: {source} → {target}");
        }
    }

    //The End command
    public void EndBackup(string sourcePath, List<string> targetPaths)
    {
        string source = Path.GetFullPath(sourcePath);
        if (!_activeBackups.TryGetValue(source, out var targets))
        {
            return;
        }

        foreach (string t in targetPaths)
        {
            string target = Path.GetFullPath(t);
            var entry = targets.FirstOrDefault(x => string.Equals(x.TargetPath, target, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                continue;
            }

            entry.Watcher.EnableRaisingEvents = false;
            entry.Watcher.Dispose();
            entry.Cts.Dispose();
            targets.Remove(entry);
            Console.WriteLine($"Stopped: {source} → {target}");
        }

        if (targets.Count == 0)
        {
            _activeBackups.TryRemove(source, out _);
        }
    }

    //The List command
    public void ListBackups()
    {
        if (_activeBackups.IsEmpty)
        {
            Console.WriteLine("No active backups.");
            return;
        }

        Console.WriteLine("Active backups:");
        foreach (var kv in _activeBackups)
        {
            Console.WriteLine($"  Source: {kv.Key}");
            foreach (var t in kv.Value)
            {
                Console.WriteLine($"    → Target: {t.TargetPath}");
            }
        }
    }

    //The Restore command
    public async Task RestoreBackupAsync(string sourcePath, string backupPath)
    {
        string source = Path.GetFullPath(sourcePath);
        string backup = Path.GetFullPath(backupPath);

        if (!Directory.Exists(backup))
        {
            Console.WriteLine($"Backup directory does not exist: {backupPath}");
            return;
        }

        Directory.CreateDirectory(source);

        Console.WriteLine($"Restoring {backup} → {source}");

        var backupFiles = GetAllFiles(backup)
            .Select(f => new { Full = f, Rel = Path.GetRelativePath(backup, f) })
            .ToList();

        var existingInSource = Directory.Exists(source)
            ? new HashSet<string>(Directory.GetFiles(source, "*.*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(source, f)), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int copied = 0, deleted = 0;

        var tasks = backupFiles.Select(async item =>
        {
            string destPath = Path.Combine(source, item.Rel);

            bool needCopy = true;
            if (File.Exists(destPath))
            {
                string hash1 = await ComputeSha256(item.Full);
                string hash2 = await ComputeSha256(destPath);
                needCopy = hash1 != hash2;
            }

            if (needCopy)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                File.Copy(item.Full, destPath, true);
                Interlocked.Increment(ref copied);
            }

            existingInSource.Remove(item.Rel);
        });

        await Task.WhenAll(tasks);

        foreach (string rel in existingInSource)
        {
            string full = Path.Combine(source, rel);
            try
            {
                if (File.Exists(full))
                {
                    File.Delete(full);
                }
                else if (Directory.Exists(full))
                {
                    Directory.Delete(full, true);
                }

                Interlocked.Increment(ref deleted);
            }
            catch { }
        }

        Console.WriteLine($"Restore finished. Updated: {copied}, Removed: {deleted}");
    }

    private static IEnumerable<string> GetAllFiles(string root) =>
        Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories);

    private static async Task<string> ComputeSha256(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        byte[] hash = await sha.ComputeHashAsync(stream);
        return BitConverter.ToString(hash).Replace("-", "");
    }

    //The shutdown
    public void ShutdownAll()
    {
        foreach (var list in _activeBackups.Values)
        {
            foreach (var t in list)
            {
                t.Watcher.EnableRaisingEvents = false;
                t.Watcher.Dispose();
                t.Cts.Dispose();
            }
        }
        _activeBackups.Clear();
    }

    private static async Task CopyDirectoryAsync(string src, string dst)
    {
        foreach (string dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(src, dst));
        }

        var tasks = Directory.GetFiles(src, "*.*", SearchOption.AllDirectories)
            .Select(f => Task.Run(() => File.Copy(f, f.Replace(src, dst), true)));
        await Task.WhenAll(tasks);
    }

    private static bool IsPathInside(string path, string parent)
    {
        string p = Path.GetFullPath(path) + Path.DirectorySeparatorChar;
        string par = Path.GetFullPath(parent) + Path.DirectorySeparatorChar;

        return p.StartsWith(par, StringComparison.OrdinalIgnoreCase);
    }
}