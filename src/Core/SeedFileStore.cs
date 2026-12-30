using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace StitchtheSpire2.Core;

// All operations finish on the caller's thread. A pending edit is read on
// the next access to this file, never committed by a timer or another profile.
internal static class SeedFileStore
{
    private sealed record Pending(
        [property: JsonRequired] long LastWrite, [property: JsonRequired] long Length,
        [property: JsonRequired] string? Original, [property: JsonRequired] string? Content,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long Previous = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long OriginalChange = 0);

    private static bool IsActive(string path) =>
        Path.GetFileName(path).StartsWith("active_run", StringComparison.OrdinalIgnoreCase);

    private static bool IsSettings(string path) =>
        Path.GetFileName(path).Equals("settings.json", StringComparison.OrdinalIgnoreCase);

    private static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException;

    private static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new StreamWriter(stream);
                writer.Write(text);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception e) when (FileError(e)) { }
        }
    }

    // Old versions could create numbered files. Read the newest one and
    // follow Previous only for settings/history deltas. Never add more slots.
    private static SortedDictionary<long, string> Slots(string path)
    {
        var slots = new SortedDictionary<long, string>();
        string directory = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(directory)) return slots;
        string prefix = Path.GetFileName(path) + ".pending";
        foreach (string file in Directory.EnumerateFiles(directory, prefix + "*"))
        {
            string suffix = Path.GetFileName(file)[prefix.Length..];
            if (suffix == "") slots[1] = file;
            else if (suffix == ".next") slots[2] = file;
            else if (suffix.Length >= 17 && suffix[0] == '.' &&
                long.TryParse(suffix.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out long n) &&
                n >= 3 && suffix == "." + n.ToString("D16", CultureInfo.InvariantCulture)) slots[n] = file;
        }
        return slots;
    }

    // Older Windows builds sometimes saved only the file change number
    // for a locked active record. New active writes require the original text.
    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint control, nint input, uint inputSize,
        [Out] byte[] output, int size, out uint bytes, nint overlapped);

    private static bool MatchesLegacyChange(string path, long expected)
    {
        if (!OperatingSystem.IsWindows() || expected >= 0) return false;
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var data = new byte[1024];
        if (!DeviceIoControl(handle, 0x000900EB, 0, 0, data, data.Length, out uint bytes, 0) ||
            bytes < 60 || BitConverter.ToUInt32(data) > bytes) return false;
        int offset = BitConverter.ToUInt16(data, 4) switch { 2 => 24, 3 when bytes >= 76 => 40, _ => 0 };
        return offset != 0 && BitConverter.ToInt64(data, offset) == -expected;
    }

    private static Pending? ReadEnvelope(string path, string slot, long number)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(slot));
            StitchState.CheckUniqueFields(doc.RootElement);
            // Deletion belongs to a live win or abandonment. Ignore old requests on read.
            if (doc.RootElement.TryGetProperty("Delete", out _) || doc.RootElement.TryGetProperty("Discard", out _))
                return null;
            var edit = doc.RootElement.Deserialize<Pending>();
            var file = new FileInfo(path);
            if (edit?.Content == null || edit.Previous < 0 || edit.Previous >= number ||
                edit.LastWrite != file.LastWriteTimeUtc.Ticks || edit.Length != file.Length) return null;
            return edit;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    // An exclusive lock could hide the original from v1.1.0. This payload
    // may corroborate an independent backup, never authorize a replacement.
    internal static string? UnverifiedOpening(string path)
    {
        try
        {
            var (number, slot) = Slots(path).LastOrDefault();
            return slot != null && ReadEnvelope(path, slot, number) is
                { Previous: 0, Original: null, OriginalChange: 0 } edit ? edit.Content : null;
        }
        catch (Exception e) when (FileError(e)) { return null; }
    }

    private static Pending? ReadStage(string path, string slot, long number, string original)
    {
        try
        {
            var edit = ReadEnvelope(path, slot, number);
            if (edit?.Content == null) return null;

            // File length and timestamp alone cannot identify a restored file.
            bool active = IsActive(path);
            if (edit.Original != null && edit.Original != original) return null;
            if (edit.Original == null && (!active || !MatchesLegacyChange(path, edit.OriginalChange))) return null;
            bool valid = active ? edit.Previous == 0 &&
                StitchState.ValidActiveEdit(edit.Content, edit.Original == null ? original : null) :
                IsSettings(path) ? StitchState.ValidSettingsEdit(edit.Content) : StitchState.ValidHistoryEdit(edit.Content);
            return valid ? edit : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string Merge(string path, string? original, string edit, bool final = false) =>
        IsSettings(path) ? StitchState.ResolveSettings(original, edit, includeDefaults: final)
            : original == null ? edit : StitchState.MergeHistory(original, edit);

    private sealed record Copy(string Path, string? Disk, SortedDictionary<long, string> Stages,
        string? Update)
    {
        internal string? Current => Update ?? Disk;

        internal void Commit(string? text)
        {
            if (text == null) File.Delete(Path);
            else if (text != Disk || Update != null) WriteAtomic(Path, text);

            // Leave the newest marker in place if an older one is still held.
            foreach (var slot in Stages.Values)
            {
                try { File.Delete(slot); }
                catch (Exception e) when (FileError(e)) { break; }
            }
        }

        internal void Stage(string text)
        {
            var file = new FileInfo(Path);
            var edit = new Pending(file.LastWriteTimeUtc.Ticks, file.Length, Disk, text);
            string slot = Stages.Count == 0 ? Path + ".pending" : Stages.Last().Value;
            WriteAtomic(slot, JsonSerializer.Serialize(edit));
        }
    }

    private static Copy Open(string path)
    {
        string original;
        try { original = File.ReadAllText(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(path, null, Slots(path), null);
        }

        var slots = Slots(path);
        string? update = null;
        long number = slots.LastOrDefault().Key;
        while (slots.TryGetValue(number, out var slot) && ReadStage(path, slot, number, original) is { } edit)
        {
            update = update == null ? edit.Content : Merge(path, edit.Content, update);
            number = edit.Previous;
        }
        return new(path, original, slots, update);
    }

    internal static string Read(string path) => ReadCurrent(path, out _);

    internal static string ReadCurrent(string path, out bool deferred)
    {
        deferred = false;
        var copy = Open(path);
        if (copy.Current is not { } text) throw new FileNotFoundException("No seed record", path);
        // A staged active record must pass Continue's checks before publication.
        if (IsActive(path) || copy.Update == null) return text;
        string merged = Merge(path, copy.Disk, text, final: true);
        try { copy.Commit(merged); }
        catch (Exception e) when (FileError(e)) { deferred = true; }
        return merged;
    }

    internal static bool WriteEdit(string path, string content)
    {
        var copy = Open(path);
        if (copy.Update is { } earlier) content = Merge(path, earlier, content);
        string merged = Merge(path, copy.Disk, content, final: true);
        try { copy.Commit(merged); return true; }
        catch (Exception e) when (FileError(e) && copy.Disk != null)
        {
            copy.Stage(content);
            return false;
        }
    }

    internal sealed class ActivePair(string primary, string? backup)
    {
        private readonly string[] _paths = backup == null ? [primary] : [primary, backup];
        private readonly Dictionary<string, string?> _expected = new();

        internal bool IsProfile(string path) => primary == path;
        internal void Observe(string path, string? text) => _expected[path] = text;

        internal sealed record MenuBaseline(string? Primary, string? Backup, bool AllKnown);

        internal MenuBaseline CaptureMenu()
        {
            bool known = true;
            string? Inspect(string path)
            {
                try { return Open(path).Current; }
                catch (Exception e) when (FileError(e)) { known = false; return null; }
            }
            return new(Inspect(primary), backup == null ? null : Inspect(backup), known);
        }

        // Check the whole pair before replacing either file. Only a new
        // game may intentionally supersede records from a previous run.
        internal bool Save(string text, bool newRun)
        {
            var copies = new List<Copy>();
            foreach (string path in _paths)
            {
                Copy copy;
                try { copy = Open(path); }
                catch (Exception e) when (FileError(e)) { continue; }
                if (!newRun && copy.Current != _expected.GetValueOrDefault(path))
                {
                    // A missing or unowned copy cannot veto the other one's progress.
                    // A changed file we previously owned still blocks the pair.
                    if (copy.Disk == null || !_expected.ContainsKey(path)) continue;
                    return false;
                }
                copies.Add(copy);
            }

            var blocked = new List<Copy>();
            foreach (var copy in copies)
            {
                try
                {
                    copy.Commit(text);
                    Observe(copy.Path, text);
                }
                catch (Exception e) when (FileError(e)) { blocked.Add(copy); }
            }

            // One current copy is enough for Continue to repair its sibling.
            // A new run must also supersede the previous run's identity.
            foreach (var copy in blocked)
            {
                if (copy.Disk == null || !newRun && copy.Update == null && blocked.Count < copies.Count) continue;
                try { copy.Stage(text); Observe(copy.Path, text); }
                catch (Exception e) when (FileError(e))
                {
                    ModLog.Warn($"[StitchtheSpire2] could not stage {copy.Path}: {e.Message}");
                }
            }
            return blocked.Count == 0 && copies.Count == _paths.Length;
        }

        internal bool Remove(MenuBaseline? selected)
        {
            var copies = _paths.Select(Open).ToArray();
            if (selected != null && selected != new MenuBaseline(copies[0].Current,
                copies.ElementAtOrDefault(1)?.Current, AllKnown: true)) return false;
            if (_expected.Count != 0 || selected == null)
                foreach (var copy in copies)
                    if (!_expected.TryGetValue(copy.Path, out var expected) || expected != copy.Current) return false;
            foreach (var copy in copies) copy.Commit(null);
            return true;
        }
    }
}
