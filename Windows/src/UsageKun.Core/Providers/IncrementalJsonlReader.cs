using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UsageKun.Core;

/// Keeps parsed usage rows, never conversation text. LocalLogUsageService
/// serializes reads. Each pass supplies fresh FileInfo objects from enumeration.
internal sealed class IncrementalJsonlReader<TRow>(string key, Func<JsonElement, TRow?> parse)
    where TRow : class
{
    private const int MaxLineBytes = 1_048_576;
    private readonly byte[] _marker = Encoding.UTF8.GetBytes($"\"{key}\"");
    private Dictionary<string, State> _states = [];

    private sealed class State
    {
        public DateTime Created;
        public DateTime Modified;
        public long Size;
        public long Offset;
        public byte[] Checkpoint = [];
        public bool SkipOversized;
        public List<TRow> Rows { get; } = [];
        public TRow? LastWithoutNewline;
    }

    public void Clear() => _states.Clear();

    public IEnumerable<TRow> Read(IEnumerable<FileInfo> files)
    {
        var previous = _states;
        _states = []; // Forget removed files, including sessions outside the newest 50.
        byte[]? buffer = null;
        foreach (var file in files)
        {
            previous.TryGetValue(file.FullName, out var known);
            State state;
            try
            {
                state = ReadFile(file, known, ref buffer);
            }
            catch (IOException) { continue; } // Rotated, truncated mid-read or locked.
            catch (UnauthorizedAccessException) { continue; }
            _states[file.FullName] = state;
            foreach (var row in state.Rows) yield return row;
            if (state.LastWithoutNewline != null) yield return state.LastWithoutNewline;
        }
    }

    private State ReadFile(FileInfo file, State? known, ref byte[]? buffer)
    {
        if (known != null && file.Length == known.Size && file.LastWriteTimeUtc == known.Modified &&
            file.CreationTimeUtc == known.Created)
            return known;

        // Permit a CLI to keep writing or rotating the log while we have it open.
        // Limit the scan to its initial length, even if a session is very busy.
        using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var size = stream.Length;
        var created = File.GetCreationTimeUtc(stream.SafeFileHandle);
        var modified = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
        var state = known != null && size > known.Size && created == known.Created &&
            Checkpoint(stream, known.Offset).AsSpan().SequenceEqual(known.Checkpoint)
            ? known : new State();
        state.Size = size;
        state.Created = created;
        state.Modified = modified;
        Scan(stream, state, buffer ??= new byte[MaxLineBytes + 1]);
        state.Checkpoint = Checkpoint(stream, state.Offset);
        return state;
    }

    // A truncate and rewrite can grow past the old length. Check both ends
    // of the previously consumed prefix without retaining any raw log bytes.
    private static byte[] Checkpoint(FileStream stream, long offset)
    {
        if (offset == 0) return [];
        Span<byte> bytes = stackalloc byte[2048];
        var count = (int)Math.Min(offset, bytes.Length);
        var first = Math.Min(count, bytes.Length / 2);
        stream.Position = 0;
        stream.ReadExactly(bytes[..first]);
        if (count > first)
        {
            stream.Position = offset - (count - first);
            stream.ReadExactly(bytes[first..count]);
        }
        return SHA256.HashData(bytes[..count]);
    }

    private void Scan(FileStream stream, State state, byte[] buffer)
    {
        stream.Position = state.Offset;
        var carried = 0;
        while (stream.Position < state.Size)
        {
            var count = (int)Math.Min(state.Size - stream.Position, buffer.Length - carried);
            stream.ReadExactly(buffer.AsSpan(carried, count));
            var end = carried + count;
            var start = 0;
            while (start < end)
            {
                var length = buffer.AsSpan(start, end - start).IndexOf((byte)'\n');
                if (length < 0) break;
                if (!state.SkipOversized && Decode(buffer.AsMemory(start, length)) is { } row)
                    state.Rows.Add(row);
                state.SkipOversized = false;
                start += length + 1;
            }
            carried = end - start;
            if (carried > MaxLineBytes) state.SkipOversized = true;
            if (state.SkipOversized) carried = 0;
            if (carried > 0) buffer.AsSpan(start, carried).CopyTo(buffer);
            state.Offset = stream.Position - carried;
        }

        // A final object may be complete before the newline arrives. Re-read it
        // from Offset on the next append instead of counting it a second time.
        state.LastWithoutNewline = Decode(buffer.AsMemory(0, carried));
    }

    private TRow? Decode(ReadOnlyMemory<byte> line)
    {
        if (line.Span.IndexOf(_marker) < 0) return null;
        if (line.Span.StartsWith(Encoding.UTF8.Preamble)) line = line[Encoding.UTF8.Preamble.Length..];
        try
        {
            using var document = JsonDocument.Parse(line);
            return parse(document.RootElement);
        }
        catch (JsonException) { return null; }
        // GetString can reject malformed UTF-8 or unpaired surrogate escapes
        // after JsonDocument successfully parsed the rest of the row.
        catch (InvalidOperationException) { return null; }
    }
}
