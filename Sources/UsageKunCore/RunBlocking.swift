import Foundation

/// Runs a call that can block, such as a Keychain prompt, without holding up the
/// main thread or one of Swift concurrency's few shared threads.
func runBlocking<T: Sendable>(_ work: @escaping @Sendable () -> T) async -> T {
    await withCheckedContinuation { continuation in
        DispatchQueue.global(qos: .userInitiated).async {
            continuation.resume(returning: work())
        }
    }
}

/// Waits for `task` for at most `limit`. Returns nil if it is still running then;
/// the task itself continues.
func value<T: Sendable>(of task: Task<T, Never>, within limit: Duration) async -> T? {
    let (results, continuation) = AsyncStream.makeStream(of: T?.self)
    Task { continuation.yield(await task.value) }
    let timer = Task {
        try? await Task.sleep(for: limit)
        continuation.yield(nil)
    }
    defer { timer.cancel() }
    return await results.first { _ in true } ?? nil
}
