import Darwin
import Foundation

/// Ephemeral local CSRF credentials. Never persisted or logged.
package struct AntigravityConnection: Equatable, Sendable {
    package let port: Int
    package let csrfToken: String

    /// Finds the local servers of the running Antigravity IDE.
    ///
    /// Reads process details straight from the kernel. Launching `ps` and `lsof`
    /// was slower and had no time limit.
    package static func discover() -> [AntigravityConnection] {
        let servers = processIDs().compactMap { pid -> (started: UInt64, connections: [AntigravityConnection])? in
            // Check the path first, so arguments of unrelated processes are never read.
            guard let path = executablePath(of: pid), isLanguageServer(path) || isHub(path),
                  let info = basicInfo(of: pid),
                  let launch = launchBytes(of: pid).flatMap(launchDetails) else { return nil }
            let found = connections(
                executablePath: path,
                parentPath: executablePath(of: pid_t(info.pbi_ppid)) ?? "",
                arguments: launch.arguments,
                environmentToken: launch.environmentToken,
                listeningPorts: listeningPorts(of: pid)
            )
            return found.isEmpty ? nil : (info.pbi_start_tvsec, found)
        }
        // Newest first: an older server can linger without answering after an IDE restart.
        return servers.sorted { $0.started > $1.started }.flatMap(\.connections)
    }

    /// Decides whether a process is the IDE's server and how to reach it.
    package static func connections(
        executablePath: String,
        parentPath: String,
        arguments: [String],
        environmentToken: String?,
        listeningPorts: Set<Int>
    ) -> [AntigravityConnection] {
        let ports: [Int]
        if isLanguageServer(executablePath) {
            ports = Array(listeningPorts.sorted().prefix(4))
        } else if isHub(executablePath), arguments.contains("--hub"),
                  parentPath.contains("/Antigravity IDE.app/Contents/"),
                  let port = value(of: "--hub-port", in: arguments).flatMap({ Int($0) }),
                  listeningPorts.contains(port) {
            // Other apps run their own `agy`, so the IDE must be the parent, and the
            // token is only ever sent to a port this very process is listening on.
            ports = [port]
        } else {
            return []
        }

        guard let token = environmentToken ?? value(of: "--csrf_token", in: arguments),
              (1...256).contains(token.utf8.count),
              token.utf8.allSatisfy({ isTokenByte($0) }) else { return [] }
        return ports.map { AntigravityConnection(port: $0, csrfToken: token) }
    }

    /// Older versions: a language server inside the app that takes its token as an argument.
    private static func isLanguageServer(_ path: String) -> Bool {
        path.contains(".app/Contents/Resources/app/extensions/antigravity/bin/")
            && ["language_server_macos_arm", "language_server_macos_x64"].contains((path as NSString).lastPathComponent)
    }

    /// Antigravity IDE 2.10.0: `~/.gemini/bin/agy --hub`. Only the folder is compared,
    /// because an update can rename the binary while it is running.
    private static func isHub(_ path: String) -> Bool {
        path.contains("/.gemini/bin/")
    }

    private static func value(of flag: String, in arguments: [String]) -> String? {
        for (index, argument) in arguments.enumerated() {
            if argument.hasPrefix(flag + "=") { return String(argument.dropFirst(flag.count + 1)) }
            if argument == flag, index + 1 < arguments.count { return arguments[index + 1] }
        }
        return nil
    }

    private static func isTokenByte(_ byte: UInt8) -> Bool {
        switch byte {
        case UInt8(ascii: "a")...UInt8(ascii: "z"), UInt8(ascii: "A")...UInt8(ascii: "Z"),
             UInt8(ascii: "0")...UInt8(ascii: "9"), UInt8(ascii: "-"), UInt8(ascii: "_"):
            true
        default:
            false
        }
    }
}

// MARK: - Kernel process details

extension AntigravityConnection {
    /// Parses a KERN_PROCARGS2 buffer: argument count, executable path, NUL padding,
    /// arguments, then environment. Only the hub's token is taken from the environment.
    package static func launchDetails(_ bytes: [UInt8]) -> (arguments: [String], environmentToken: String?)? {
        let countSize = MemoryLayout<Int32>.size
        guard bytes.count > countSize else { return nil }
        let argumentCount = Int(bytes.withUnsafeBytes { $0.loadUnaligned(as: Int32.self) })
        let afterPath = bytes[countSize...].drop { $0 != 0 }.drop { $0 == 0 }
        let strings = afterPath.split(separator: 0, omittingEmptySubsequences: false)
        guard argumentCount > 0, strings.count >= argumentCount else { return nil }

        let tokenKey = "ANTIGRAVITY_SERVER_CSRF_TOKEN="
        let tokenEntry = strings.dropFirst(argumentCount)
            .prefix { !$0.isEmpty }
            .first { $0.starts(with: tokenKey.utf8) }
        return (
            strings.prefix(argumentCount).map { String(decoding: $0, as: UTF8.self) },
            tokenEntry.map { String(decoding: $0.dropFirst(tokenKey.utf8.count), as: UTF8.self) }
        )
    }

    /// TCP ports this process accepts connections on through 127.0.0.1.
    package static func listeningPorts(of pid: pid_t) -> Set<Int> {
        let stride = MemoryLayout<proc_fdinfo>.stride
        let needed = proc_pidinfo(pid, PROC_PIDLISTFDS, 0, nil, 0)
        guard needed > 0 else { return [] }
        var descriptors = [proc_fdinfo](repeating: proc_fdinfo(), count: Int(needed) / stride + 32)
        let written = proc_pidinfo(pid, PROC_PIDLISTFDS, 0, &descriptors, Int32(descriptors.count * stride))
        guard written > 0 else { return [] }

        var ports = Set<Int>()
        for descriptor in descriptors.prefix(Int(written) / stride) where descriptor.proc_fdtype == PROX_FDTYPE_SOCKET {
            var info = socket_fdinfo()
            let size = Int32(MemoryLayout<socket_fdinfo>.size)
            guard proc_pidfdinfo(pid, descriptor.proc_fd, PROC_PIDFDSOCKETINFO, &info, size) == size,
                  info.psi.soi_kind == SOCKINFO_TCP,
                  info.psi.soi_proto.pri_tcp.tcpsi_state == TSI_S_LISTEN else { continue }
            let local = info.psi.soi_proto.pri_tcp.tcpsi_ini
            let isReachable: Bool
            if info.psi.soi_family == AF_INET {
                let address = local.insi_laddr.ina_46.i46a_addr4.s_addr
                isReachable = address == INADDR_ANY || address == INADDR_LOOPBACK.bigEndian
            } else {
                // `::` also accepts IPv4. `::1` does not, and another process
                // could own the same port number on 127.0.0.1.
                let address = local.insi_laddr.ina_6.__u6_addr.__u6_addr32
                isReachable = info.psi.soi_family == AF_INET6 && address == (0, 0, 0, 0)
            }
            if isReachable {
                ports.insert(Int(UInt16(bigEndian: UInt16(truncatingIfNeeded: local.insi_lport))))
            }
        }
        return ports.subtracting([0])
    }

    private static func processIDs() -> [pid_t] {
        let stride = MemoryLayout<pid_t>.stride
        let needed = proc_listpids(UInt32(PROC_UID_ONLY), getuid(), nil, 0)
        guard needed > 0 else { return [] }
        var pids = [pid_t](repeating: 0, count: Int(needed) / stride + 32)
        let written = proc_listpids(UInt32(PROC_UID_ONLY), getuid(), &pids, Int32(pids.count * stride))
        return pids.prefix(max(0, Int(written)) / stride).filter { $0 > 0 }
    }

    private static func executablePath(of pid: pid_t) -> String? {
        var bytes = [UInt8](repeating: 0, count: 4 * Int(MAXPATHLEN))
        let length = proc_pidpath(pid, &bytes, UInt32(bytes.count))
        return length > 0 ? String(decoding: bytes.prefix(Int(length)), as: UTF8.self) : nil
    }

    private static func basicInfo(of pid: pid_t) -> proc_bsdinfo? {
        var info = proc_bsdinfo()
        let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        return proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size) == size ? info : nil
    }

    private static func launchBytes(of pid: pid_t) -> [UInt8]? {
        var name = [CTL_KERN, KERN_PROCARGS2, pid]
        var size = 0
        guard sysctl(&name, 3, nil, &size, nil, 0) == 0, size > 0 else { return nil }
        var bytes = [UInt8](repeating: 0, count: size)
        guard sysctl(&name, 3, &bytes, &size, nil, 0) == 0 else { return nil }
        return Array(bytes.prefix(size))
    }
}
