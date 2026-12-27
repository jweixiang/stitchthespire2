using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace StitchtheSpire2.Core;

/// <summary>Atomic, ordered writes for the mod's JSON files.</summary>
internal static class SeedFileStore
{
    // Capture the path and serialized value on the game thread. A delayed
    // operation must never consult the current profile or mutable run state.
    private sealed record Pending(
        [property: JsonRequired] long LastWrite, [property: JsonRequired] long Length,
        [property: JsonRequired] string? Original, [property: JsonRequired] string? Content,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long Previous = 0);

    private readonly record struct StageStamp(long Slot, long LastWrite, long Length);

    // Once the target has been committed, only sidecar cleanup may retry.
    private sealed class Work(Pending? update)
    {
        internal Pending? Update = update;
        internal bool RetryStage;
        internal bool LockedAtWrite;
        internal bool OrphanCleanup;
        internal StageStamp? CleanupHead;
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Work> Waiting = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private static readonly List<(string Path, string Text)> LastRecords = new();

    internal static bool IsBusy(string path, Exception error)
    {
        // On Windows, replacing an open file can report ERROR_ACCESS_DENIED
        // as well as ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION.
        if (error is not (IOException or UnauthorizedAccessException) ||
            (error.HResult & 0xffff) is not (5 or 32 or 33) || !File.Exists(path))
        {
            return false;
        }
        return (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0;
    }

    private static string ReadDisk(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static bool IsActiveRecord(string path) =>
        Path.GetFileName(path).StartsWith("active_run", StringComparison.OrdinalIgnoreCase);

    // An exclusive reader can hide the original even from the process
    // that just wrote it. Keep the last committed records for that case.
    private static void RememberRecord(string path, string? text)
    {
        if (!IsActiveRecord(path)) return;
        LastRecords.RemoveAll(item => Waiting.Comparer.Equals(item.Path, path));
        if (text == null) return;
        LastRecords.Add((path, text));
        if (LastRecords.Count > 8) LastRecords.RemoveAt(0);
    }

    private static string? KnownOriginal(string path, FileInfo target)
    {
        if (!IsActiveRecord(path)) return null;
        bool Matches(Pending? update) => update?.Original != null &&
            update.LastWrite == target.LastWriteTimeUtc.Ticks && update.Length == target.Length;
        if (Waiting.TryGetValue(path, out var work) && Matches(work.Update)) return work.Update!.Original;
        var cached = LastRecords.Find(item => Waiting.Comparer.Equals(item.Path, path)).Text;
        if (cached != null) return cached;

        // Earlier builds could lose the original on a later exclusive lock.
        // A lower slot for the same target can still supply the comparison.
        foreach (long slot in Stages(path).Keys.Reverse())
        {
            try
            {
                var earlier = ReadStage(path, slot);
                if (Matches(earlier)) return earlier!.Original;
            }
            catch (Exception e) when (IsBusy(path, e)) { }
        }
        return null;
    }

    private static bool Unchanged(string path, Pending pending, bool localRead = false)
    {
        var target = new FileInfo(path);
        if (!target.Exists || target.LastWriteTimeUtc.Ticks != pending.LastWrite || target.Length != pending.Length)
        {
            return false;
        }
        if (pending.Original == null && !IsActiveRecord(path)) return true;

        // A live run can see its own queued changes while the reader is
        // still open. Disk recovery and every commit must check the target.
        string text;
        try { text = ReadDisk(path); }
        catch (Exception e) when (localRead && IsBusy(path, e)) { return true; }
        string? original = pending.Original ?? KnownOriginal(path, target);
        return original != null ? text == original : StitchState.CanReplaceActiveRun(text);
    }

    // The first two names are also used by earlier builds. Discover later
    // slots by name alone: even reading a locked, superseded file may fail.
    // Ignore scratch files and unrelated names sharing the same prefix.
    private static SortedDictionary<long, string> Stages(string path)
    {
        var stages = new SortedDictionary<long, string>();
        string first = path + ".pending";
        if (File.Exists(first)) stages.Add(1, first);
        if (File.Exists(first + ".next")) stages.Add(2, first + ".next");

        string directory = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(directory)) return stages;
        string prefix = Path.GetFileName(first) + ".";
        foreach (string file in Directory.EnumerateFiles(directory, prefix + "*"))
        {
            string name = Path.GetFileName(file);
            if (name.Length >= prefix.Length + 16 &&
                long.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                    out long slot) && slot >= 3 && name.EndsWith(SlotSuffix(slot), StringComparison.Ordinal))
            {
                stages.Add(slot, file);
            }
        }
        return stages;
    }

    private static string SlotSuffix(long slot) => slot switch
    {
        1 => "",
        2 => ".next",
        _ => "." + slot.ToString("D16", CultureInfo.InvariantCulture)
    };

    // Only numbered active records have a delete-on-abandon lifecycle.
    // Stages checks the suffix, including the exact width of numbered slots.
    private static readonly Regex ActiveStageName = new(
        @"\A(active_run([1-9][0-9]*)(?:\.backup)?\.json)\.pending(?:\.|\z)");

    internal static void CleanOrphanedStages(string directory)
    {
        if (!Directory.Exists(directory)) return;
        lock (Gate)
        {
            var targets = new HashSet<string>(Waiting.Comparer);
            foreach (string file in Directory.EnumerateFiles(directory, "active_run*.json.pending*"))
            {
                var match = ActiveStageName.Match(Path.GetFileName(file));
                if (match.Success && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                {
                    targets.Add(Path.Combine(directory, match.Groups[1].Value));
                }
            }
            foreach (string target in targets)
            {
                if (Waiting.ContainsKey(target)) continue;
                try { CleanIfMissing(target); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    ModLog.Warn($"[StitchtheSpire2] could not clean pending files for {Path.GetFileName(target)}: {e.Message}");
                }
            }
        }
    }

    // File.Exists also returns false for access errors. Only a confirmed
    // missing target makes its pending updates impossible to apply.
    private static bool Missing(string path)
    {
        try { File.GetAttributes(path); return false; }
        catch (FileNotFoundException) { return true; }
    }

    private static bool CleanIfMissing(string path)
    {
        if (!Missing(path)) return false;
        RemoveStaged(path, orphanOnly: true);
        return true;
    }

    private static Pending? ReadStage(string path, long slot)
    {
        string sidecar = path + ".pending" + SlotSuffix(slot);
        try { return JsonSerializer.Deserialize<Pending>(ReadDisk(sidecar)); }
        catch (JsonException) { return null; }
    }

    // If a stage cannot be read, a later delta can still refer to its slot.
    private static Pending? FindPending(string path, out long slot)
    {
        slot = 0;
        if (Waiting.TryGetValue(path, out var work))
        {
            if (work.Update is { } update)
            {
                bool localRead = work.LockedAtWrite || !IsActiveRecord(path);
                return Unchanged(path, update, localRead) ? update : null;
            }
            // A different process can start a run or stage a newer update
            // before the next cleanup retry.
            if ((!work.OrphanCleanup || Missing(path)) && work.CleanupHead == NewestStage(Stages(path)))
                return null;
            Waiting.Remove(path);
        }
        slot = Stages(path).Keys.LastOrDefault();
        if (slot == 0) return null;
        if (IsActiveRecord(path) && CleanIfMissing(path)) return null;
        var pending = ReadStage(path, slot);
        return pending != null && Unchanged(path, pending) ? pending : null;
    }

    // A blocked merge leaves its new entries in a higher slot. Follow only
    // explicit links, since ordinary stages already include all prior edits.
    private static string? Resolve(string path, string? content, Func<string, string, string>? merge, long previous)
    {
        if (merge == null || content == null) return content;
        while (previous > 0)
        {
            var earlier = ReadStage(path, previous);
            if (earlier?.Content == null || !Unchanged(path, earlier)) break;
            if (earlier.Previous >= previous) throw new JsonException("invalid pending update order");
            content = merge(earlier.Content, content);
            previous = earlier.Previous;
        }
        return File.Exists(path) ? merge(ReadDisk(path), content) : content;
    }

    // The caller of Read validates an active record against the game save
    // and writes it back only on success. Settings and history can finish
    // interrupted writes as soon as their contents have been validated.
    internal static string Read(string path, Func<string, string, string>? merge = null) =>
        ReadCore(path, static json => json, merge, retry: merge != null);

    internal static T ReadAndRetry<T>(string path, Func<string, T> parse, Func<string, string, string>? merge = null) =>
        ReadCore(path, parse, merge, retry: true);

    private static T ReadCore<T>(string path, Func<string, T> parse, Func<string, string, string>? merge, bool retry)
    {
        lock (Gate)
        {
            // Continue can run before the first retry. The caller still
            // validates the record's version, run identity and contents.
            if (FindPending(path, out _) is { } pending)
            {
                string? content = Resolve(path, pending.Content, merge, pending.Previous);
                if (content == null)
                {
                    if (!Waiting.ContainsKey(path)) Queue(path, pending, null);
                    throw new FileNotFoundException("Pending deletion", path);
                }
                T result = parse(content);
                if (retry && !Waiting.ContainsKey(path))
                {
                    Queue(path, pending, merge);
                }
                return result;
            }
            return parse(ReadDisk(path));
        }
    }

    // A null payload is an ordered deletion. Abandon and victory supersede
    // a queued transition, even if the reader still holds the old file.
    internal static void Write(string path, string? content, Func<string, string, string>? merge = null)
    {
        lock (Gate)
        {
            long previous = 0;
            try
            {
                if (merge != null && content != null)
                {
                    var earlier = FindPending(path, out previous);
                    if (earlier?.Content != null) content = merge(earlier.Content, content);
                    previous = earlier?.Previous ?? 0;
                }
                Commit(path, Resolve(path, content, merge, previous));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && File.Exists(path))
            {
                bool busy = IsBusy(path, e);
                // A failed deletion must still cancel any pending transition.
                if (!busy && content != null) throw;
                var file = new FileInfo(path);
                bool locked = false;
                string? original;
                try { original = ReadDisk(path); }
                catch (Exception readError) when (IsBusy(path, readError))
                {
                    locked = true;
                    original = KnownOriginal(path, file);
                }
                var pending = new Pending(file.LastWriteTimeUtc.Ticks, file.Length, original, content, previous);
                // Keep the retry even when the directory cannot accept a new file.
                var work = Queue(path, pending, merge);
                work.LockedAtWrite = locked;
                work.RetryStage = true;
                Stage(path, pending);
                work.RetryStage = false;
                if (!busy) throw;
                return;
            }
            Waiting.Remove(path);
            RemoveStaged(path, orphanOnly: content == null);
        }
    }

    private static void Stage(string path, Pending pending)
    {
        string json = JsonSerializer.Serialize(pending);
        // Reuse the newest slot until it too is locked. Never move back
        // to a lower slot just because its reader has closed.
        long newest = Stages(path).Keys.LastOrDefault();
        // The earlier lock might have closed since Write. Do not overwrite
        // the very slot this delta needs to finish its merge.
        if (pending.Previous == long.MaxValue) throw new IOException("no free pending slot");
        for (long slot = Math.Max(pending.Previous + 1, newest); ; slot++)
        {
            string sidecar = path + ".pending" + SlotSuffix(slot);
            try
            {
                Commit(sidecar, json, durable: true);
                return;
            }
            catch (Exception e) when (slot < long.MaxValue && IsBusy(sidecar, e)) { }
        }
    }

    private static StageStamp? NewestStage(SortedDictionary<long, string> stages)
    {
        if (stages.Count == 0) return null;
        var newest = stages.Last();
        var file = new FileInfo(newest.Value);
        try { return new StageStamp(newest.Key, file.LastWriteTimeUtc.Ticks, file.Length); }
        catch (FileNotFoundException) { return null; }
    }

    private static bool RemoveStaged(string path, bool orphanOnly, Work? work = null)
    {
        var stages = Stages(path);
        if (NewestStage(stages) is not { } head || (orphanOnly && !Missing(path))) return true;
        // Writers replace the highest slot or advance to a new one. A
        // delayed cleanup owns only the generation it first tried to remove.
        if (work?.CleanupHead is { } expected && head != expected) return true;

        // Stop at the first held file. A restart midway through cleanup
        // must never see an older change as the latest one.
        foreach (string sidecar in stages.Values)
        {
            try { File.Delete(sidecar); }
            catch (Exception e) when (IsBusy(sidecar, e))
            {
                var cleanup = work ?? Queue(path, null, null);
                cleanup.OrphanCleanup = orphanOnly;
                cleanup.CleanupHead = head;
                return false;
            }
        }
        return true;
    }

    private static Work Queue(string path, Pending? pending, Func<string, string, string>? merge)
    {
        var work = new Work(pending);
        Waiting[path] = work;
        _ = RetryAsync(path, work, merge);
        return work;
    }

    private static async Task RetryAsync(string path, Work work, Func<string, string, string>? merge)
    {
        for (int delay = 20; ; delay = Math.Min(delay * 2, 5000))
        {
            await Task.Delay(delay).ConfigureAwait(false);
            lock (Gate)
            {
                if (!Waiting.TryGetValue(path, out var latest) || !ReferenceEquals(latest, work))
                {
                    return;
                }
                try
                {
                    if (work.Update is { } pending && Unchanged(path, pending))
                    {
                        Commit(path, Resolve(path, pending.Content, merge, pending.Previous));
                        work.OrphanCleanup = pending.Content == null;
                    }
                    work.Update = null;
                    if (!RemoveStaged(path, work.OrphanCleanup, work)) continue;
                }
                catch (Exception e) when (work.Update != null && IsBusy(path, e))
                {
                    if (work.RetryStage)
                    {
                        try
                        {
                            Stage(path, work.Update);
                            work.RetryStage = false;
                        }
                        catch (Exception stageError) when (stageError is IOException or UnauthorizedAccessException) { }
                    }
                    continue;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    // Preserve the staged data on a permanent error or an
                    // unsupported history. A later read can retry recovery.
                }
                Waiting.Remove(path);
                return;
            }
        }
    }

    private static void Commit(string path, string? content, bool durable = false)
    {
        if (content == null)
        {
            File.Delete(path);
            RememberRecord(path, null);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new StreamWriter(stream);
                writer.Write(content);
                writer.Flush();
                if (durable) stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            if (!durable) RememberRecord(path, content);
        }
        catch
        {
            CleanUp(temp);
            throw;
        }
    }

    private static void CleanUp(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A scratch file is never read.
        }
    }
}
