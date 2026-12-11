import Foundation
import Network

public final class HttpServer: @unchecked Sendable {
    private let sampler = SystemSampler()
    private let cache = StatsCache()
    private var limiter: RateLimiter
    private var config: AppConfig
    private let lock = NSLock()
    private var listener: NWListener?
    private let encoder: JSONEncoder = {
        let e = JSONEncoder()
        e.outputFormatting = []
        return e
    }()

    public init(config: AppConfig) {
        self.config = config
        self.limiter = RateLimiter(perSec: config.rateLimitPerSec, burst: config.rateLimitBurst)
    }

    public func updateConfig(_ config: AppConfig) {
        lock.lock()
        defer { lock.unlock() }
        self.config = config
        limiter.update(perSec: config.rateLimitPerSec, burst: config.rateLimitBurst)
    }

    public func start() throws {
        lock.lock()
        let cfg = config
        lock.unlock()

        let params = NWParameters.tcp
        let port = NWEndpoint.Port(rawValue: UInt16(cfg.port))!
        let listener = try NWListener(using: params, on: port)
        listener.newConnectionHandler = { [weak self] connection in
            self?.handle(connection)
        }
        listener.start(queue: .global(qos: .utility))
        self.listener = listener
    }

    public func stop() {
        listener?.cancel()
        listener = nil
    }

    private func handle(_ connection: NWConnection) {
        connection.start(queue: .global(qos: .utility))
        receive(on: connection, buffer: Data())
    }

    private func receive(on connection: NWConnection, buffer: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 64 * 1024) { [weak self] data, _, isComplete, error in
            guard let self else { return }
            if error != nil {
                connection.cancel()
                return
            }
            var buf = buffer
            if let data { buf.append(data) }
            if let range = buf.range(of: Data("\r\n\r\n".utf8)) {
                let headerData = buf.subdata(in: buf.startIndex..<range.lowerBound)
                let request = String(data: headerData, encoding: .utf8) ?? ""
                self.respond(to: request, connection: connection)
                return
            }
            if isComplete {
                connection.cancel()
                return
            }
            if buf.count > 64 * 1024 {
                connection.cancel()
                return
            }
            self.receive(on: connection, buffer: buf)
        }
    }

    private func respond(to request: String, connection: NWConnection) {
        let lines = request.split(separator: "\r\n", omittingEmptySubsequences: false)
        let first = lines.first.map(String.init) ?? ""
        let parts = first.split(separator: " ")
        let method = parts.count > 0 ? String(parts[0]).uppercased() : ""
        let path = parts.count > 1 ? String(parts[1]).split(separator: "?").first.map(String.init) ?? "/" : "/"
        let remote = connection.endpoint.debugDescription

        let cors = [
            "Access-Control-Allow-Origin: *",
            "Access-Control-Allow-Methods: GET, OPTIONS",
            "Access-Control-Allow-Headers: *"
        ]

        if method == "OPTIONS" {
            send(connection: connection, status: 204, reason: "No Content", headers: cors, body: Data())
            return
        }

        if method != "GET" {
            sendJSON(connection: connection, status: 405, body: #"{"error":"method_not_allowed"}"#, extra: cors)
            return
        }

        if path == "/api/v1/health" {
            let health = HealthResponse()
            if let data = try? encoder.encode(health), let s = String(data: data, encoding: .utf8) {
                sendJSON(connection: connection, status: 200, body: s, extra: cors)
            } else {
                sendJSON(connection: connection, status: 500, body: #"{"error":"internal"}"#, extra: cors)
            }
            return
        }

        if path == "/api/v1/stats" {
            lock.lock()
            let cfg = config
            lock.unlock()
            if !limiter.tryAcquire(remote) {
                sendJSON(connection: connection, status: 429, body: #"{"error":"rate_limited"}"#,
                         extra: cors + ["Retry-After: 1"])
                return
            }
            if let cached = cache.tryGet(ttlMs: cfg.cacheTtlMs) {
                sendJSON(connection: connection, status: 200, body: cached, extra: cors)
                return
            }
            let snap = sampler.sample()
            guard let data = try? encoder.encode(snap), let json = String(data: data, encoding: .utf8) else {
                sendJSON(connection: connection, status: 500, body: #"{"error":"internal"}"#, extra: cors)
                return
            }
            cache.set(json: json, ttlMs: cfg.cacheTtlMs)
            sendJSON(connection: connection, status: 200, body: json, extra: cors)
            return
        }

        sendJSON(connection: connection, status: 404, body: #"{"error":"not_found"}"#, extra: cors)
    }

    private func sendJSON(connection: NWConnection, status: Int, body: String, extra: [String]) {
        var headers = extra
        headers.append("Content-Type: application/json; charset=utf-8")
        send(connection: connection, status: status, reason: reason(status), headers: headers, body: Data(body.utf8))
    }

    private func send(connection: NWConnection, status: Int, reason: String, headers: [String], body: Data) {
        var response = "HTTP/1.1 \(status) \(reason)\r\n"
        response += "Content-Length: \(body.count)\r\n"
        response += "Connection: close\r\n"
        for h in headers { response += h + "\r\n" }
        response += "\r\n"
        var data = Data(response.utf8)
        data.append(body)
        connection.send(content: data, completion: .contentProcessed { _ in
            connection.cancel()
        })
    }

    private func reason(_ status: Int) -> String {
        switch status {
        case 200: return "OK"
        case 204: return "No Content"
        case 404: return "Not Found"
        case 405: return "Method Not Allowed"
        case 429: return "Too Many Requests"
        default: return "Error"
        }
    }
}
