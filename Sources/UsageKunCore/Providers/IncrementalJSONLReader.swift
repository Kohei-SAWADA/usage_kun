import Darwin
import Foundation

/// Parses append-only JSONL logs once, then reads only the bytes added since.
///
/// CLI session logs grow to hundreds of megabytes, and most of that is conversation
/// content without usage numbers. Re-reading them on every refresh kept a CPU core
/// busy, so the few parsed rows are remembered per file.
package struct IncrementalJSONLReader<Row> {
    private struct FileState {
        var inode: ino_t
        /// Size and modification time at the last complete scan.
        var size: off_t = -1
        var modified = timespec()
        /// End of the last newline-terminated row that was handled.
        var offset: off_t = 0
        /// The bytes just before `offset`. A mismatch means the file was rewritten.
        var lastBytes: [UInt8] = []
        var rows: [Row] = []
        /// A final row without its newline yet. It is read again next time.
        var unterminatedRow: Row?

        var allRows: [Row] { unterminatedRow.map { rows + [$0] } ?? rows }
    }

    private let marker: [UInt8]
    private var states: [String: FileState] = [:]

    /// Only rows whose raw JSON contains `key` as a string are decoded.
    package init(key: String) {
        marker = Array("\"\(key)\"".utf8)
    }

    /// Forgets every file that is not in `files`.
    package mutating func retain(_ files: [URL]) {
        let paths = Set(files.map(\.path))
        states = states.filter { paths.contains($0.key) }
    }

    package mutating func rows(in file: URL, parse: ([String: Any]) -> Row?) -> [Row] {
        let path = file.path
        // Taken out while it changes, so appending does not copy the stored rows.
        let known = states.removeValue(forKey: path)
        var info = stat()
        guard stat(path, &info) == 0 else { return [] }
        if let known, Self.isUnchanged(known, info) {
            states[path] = known
            return known.allRows
        }

        let descriptor = open(path, O_RDONLY | O_CLOEXEC)
        guard descriptor >= 0 else { return [] }
        defer { close(descriptor) }
        guard fstat(descriptor, &info) == 0 else { return [] }

        var state = FileState(inode: info.st_ino)
        if let known, known.inode == info.st_ino, Self.isContinuation(known, descriptor) {
            state = known
        }
        state.size = -1
        if scan(descriptor, into: &state, parse: parse) {
            state.size = info.st_size
            state.modified = info.st_mtimespec
        }
        states[path] = state
        return state.allRows
    }

    private static func isUnchanged(_ state: FileState, _ info: stat) -> Bool {
        state.inode == info.st_ino && state.size == info.st_size
            && state.modified.tv_sec == info.st_mtimespec.tv_sec
            && state.modified.tv_nsec == info.st_mtimespec.tv_nsec
    }

    private static func isContinuation(_ state: FileState, _ descriptor: Int32) -> Bool {
        let count = state.lastBytes.count
        guard count > 0 else { return state.offset == 0 }
        var bytes = [UInt8](repeating: 0, count: count)
        return pread(descriptor, &bytes, count, state.offset - off_t(count)) == count && bytes == state.lastBytes
    }

    /// Returns false when it stopped early. Rows handled so far stay valid either way.
    /// Reads into a private buffer: a mapped file would crash if a CLI truncated it.
    private func scan(_ descriptor: Int32, into state: inout FileState, parse: ([String: Any]) -> Row?) -> Bool {
        var buffer = [UInt8](repeating: 0, count: 1 << 20)
        var filled = 0 // Unhandled bytes in the buffer, starting at `state.offset`.
        var searched = 0 // Leading bytes already known to contain no newline.

        while true {
            guard !Task.isCancelled else { return false }
            if filled == buffer.count {
                buffer.append(contentsOf: repeatElement(0, count: buffer.count))
            }
            let count = buffer.withUnsafeMutableBytes {
                pread(descriptor, $0.baseAddress! + filled, $0.count - filled, state.offset + off_t(filled))
            }
            guard count >= 0 else { return false }
            if count == 0 { break }
            filled += count

            var handled = 0
            buffer.withUnsafeBytes { bytes in
                let start = bytes.baseAddress!
                while let newline = memchr(start + searched, 0x0A, filled - searched) {
                    let end = UnsafeRawPointer(newline) - start
                    if let row = decode(start + handled, count: end - handled, parse: parse) {
                        state.rows.append(row)
                    }
                    handled = end + 1
                    searched = handled
                }
            }
            if handled > 0 {
                state.lastBytes = Array((state.lastBytes + buffer[max(0, handled - 1024)..<handled]).suffix(1024))
                state.offset += off_t(handled)
                filled -= handled
                buffer.withUnsafeMutableBytes { _ = memmove($0.baseAddress!, $0.baseAddress! + handled, filled) }
            }
            searched = filled
        }

        state.unterminatedRow = buffer.withUnsafeBytes { decode($0.baseAddress!, count: filled, parse: parse) }
        return true
    }

    private func decode(_ line: UnsafeRawPointer, count: Int, parse: ([String: Any]) -> Row?) -> Row? {
        guard memmem(line, count, marker, marker.count) != nil else { return nil }
        return autoreleasepool {
            let data = Data(bytes: line, count: count)
            guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return nil }
            return parse(object)
        }
    }
}
