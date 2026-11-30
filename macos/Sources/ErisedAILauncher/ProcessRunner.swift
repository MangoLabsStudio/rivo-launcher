import Foundation

struct ProcessResult {
    var exitCode: Int32
    var standardOutput: String
    var standardError: String
}

enum ProcessRunner {
    static func run(
        executable: String,
        arguments: [String],
        environment: [String: String]? = nil,
        currentDirectory: URL? = nil,
        stdin: String? = nil,
        timeout: TimeInterval,
        onLine: ((String) -> Void)? = nil
    ) throws -> ProcessResult {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = arguments
        if let currentDirectory {
            process.currentDirectoryURL = currentDirectory
        }
        var env = ProcessInfo.processInfo.environment
        if let environment {
            for (key, value) in environment {
                env[key] = value
            }
        }
        process.environment = env

        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        let stdinPipe = Pipe()
        process.standardOutput = stdoutPipe
        process.standardError = stderrPipe
        process.standardInput = stdinPipe

        let outputLock = NSLock()
        var stdout = ""
        var stderr = ""
        let handleLine: (String, Bool) -> Void = { line, isError in
            outputLock.lock()
            if isError {
                stderr += line + "\n"
            } else {
                stdout += line + "\n"
            }
            outputLock.unlock()
            if !line.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                onLine?(line)
            }
        }

        stdoutPipe.fileHandleForReading.readabilityHandler = { handle in
            emitLines(from: handle, isError: false, handleLine: handleLine)
        }
        stderrPipe.fileHandleForReading.readabilityHandler = { handle in
            emitLines(from: handle, isError: true, handleLine: handleLine)
        }

        try process.run()
        if let stdin {
            stdinPipe.fileHandleForWriting.write(Data(stdin.utf8))
        }
        try? stdinPipe.fileHandleForWriting.close()

        let deadline = Date().addingTimeInterval(timeout)
        while process.isRunning && Date() < deadline {
            RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.05))
        }
        if process.isRunning {
            process.terminate()
            throw UserFacingError(message: "操作超时，请检查网络后重试。")
        }
        process.waitUntilExit()
        stdoutPipe.fileHandleForReading.readabilityHandler = nil
        stderrPipe.fileHandleForReading.readabilityHandler = nil
        emitLines(from: stdoutPipe.fileHandleForReading, isError: false, handleLine: handleLine)
        emitLines(from: stderrPipe.fileHandleForReading, isError: true, handleLine: handleLine)

        outputLock.lock()
        let result = ProcessResult(
            exitCode: process.terminationStatus,
            standardOutput: stdout,
            standardError: stderr
        )
        outputLock.unlock()
        return result
    }

    static func lastUsefulLine(_ result: ProcessResult) -> String {
        let lines = (result.standardError + "\n" + result.standardOutput)
            .split(whereSeparator: \.isNewline)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
        return lines.last ?? "没有返回具体原因。"
    }

    private static func emitLines(
        from handle: FileHandle,
        isError: Bool,
        handleLine: (String, Bool) -> Void
    ) {
        let data = handle.availableData
        guard !data.isEmpty, let chunk = String(data: data, encoding: .utf8) else { return }
        for line in chunk.split(omittingEmptySubsequences: false, whereSeparator: \.isNewline) {
            let text = String(line)
            if !text.isEmpty {
                handleLine(text, isError)
            }
        }
    }
}

enum Downloader {
    static func isGzip(_ url: URL) -> Bool {
        guard let handle = try? FileHandle(forReadingFrom: url) else { return false }
        defer { try? handle.close() }
        let magic = handle.readData(ofLength: 2)
        return magic == Data([0x1F, 0x8B])
    }

    static func download(
        url: URL,
        to destination: URL,
        timeout: TimeInterval = 30 * 60,
        resume: Bool = true,
        onProgress: ((Int64, Int64) -> Void)? = nil
    ) throws {
        try FileManager.default.createDirectory(
            at: destination.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        var request = URLRequest(url: url, timeoutInterval: timeout)
        request.setValue(ErisedRelayAPI.productUserAgent, forHTTPHeaderField: "User-Agent")
        if resume, FileManager.default.fileExists(atPath: destination.path) {
            let existing = try FileManager.default.attributesOfItem(atPath: destination.path)[.size] as? Int64 ?? 0
            if existing > 0 {
                request.setValue("bytes=\(existing)-", forHTTPHeaderField: "Range")
            }
        } else if FileManager.default.fileExists(atPath: destination.path) {
            try FileManager.default.removeItem(at: destination)
        }

        let semaphore = DispatchSemaphore(value: 0)
        var capturedError: Error?
        let task = URLSession.shared.downloadTask(with: request) { temp, response, error in
            defer { semaphore.signal() }
            if let error {
                capturedError = error
                return
            }
            guard let temp, let http = response as? HTTPURLResponse else {
                capturedError = UserFacingError(message: "下载没有完成，请稍后重试。")
                return
            }
            if http.statusCode == 416 {
                return
            }
            if !(200...299).contains(http.statusCode) {
                capturedError = UserFacingError(message: "下载失败（HTTP \(http.statusCode)）。")
                return
            }
            do {
                if http.statusCode == 206, FileManager.default.fileExists(atPath: destination.path) {
                    let handle = try FileHandle(forWritingTo: destination)
                    try handle.seekToEnd()
                    try handle.write(contentsOf: Data(contentsOf: temp))
                    try handle.close()
                } else {
                    if FileManager.default.fileExists(atPath: destination.path) {
                        try FileManager.default.removeItem(at: destination)
                    }
                    try FileManager.default.moveItem(at: temp, to: destination)
                }
            } catch {
                capturedError = error
            }
        }
        let observation = task.progress.observe(\.fractionCompleted) { progress, _ in
            onProgress?(Int64(progress.completedUnitCount), Int64(progress.totalUnitCount))
        }
        task.resume()
        if semaphore.wait(timeout: .now() + timeout) == .timedOut {
            task.cancel()
            observation.invalidate()
            throw UserFacingError(message: "下载超时，请检查网络后重试。")
        }
        observation.invalidate()
        if let capturedError {
            throw capturedError
        }
    }
}
