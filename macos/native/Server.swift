import Foundation
import Network

struct HTTPResource {
    static func resolve(_ request: String, root: URL) -> (Int, String, Data) {
        let lines = request.components(separatedBy: "\r\n")
        let first = (lines.first ?? "").split(separator: " ")
        guard first.count == 3, first[0] == "GET", first[2] == "HTTP/1.1",
              lines.dropFirst().contains(where: { $0.lowercased() == "host: 127.0.0.1:47983" }) else {
            return (400, "text/plain", Data("Bad request".utf8))
        }
        let raw = String(first[1]).components(separatedBy: "?")[0]
        guard let decoded = raw.removingPercentEncoding, decoded.hasPrefix("/"), !decoded.contains("\\"), !decoded.contains("\0"), !decoded.split(separator: "/").contains("..") else {
            return (403, "text/plain", Data())
        }
        let relative = decoded == "/" ? "index.html" : String(decoded.dropFirst())
        let file = root.appendingPathComponent(relative).resolvingSymlinksInPath()
        guard file.path.hasPrefix(root.resolvingSymlinksInPath().path + "/"),
              let bytes = try? Data(contentsOf: file) else { return (404, "text/plain", Data()) }
        let types = ["html":"text/html; charset=utf-8", "mjs":"text/javascript", "js":"text/javascript", "css":"text/css", "json":"application/json", "png":"image/png", "svg":"image/svg+xml", "ico":"image/x-icon", "woff2":"font/woff2"]
        guard let mime = types[file.pathExtension] else { return (403,"text/plain",Data()) }
        return (200,mime,bytes)
    }
}
final class LocalServer {
    var listener: NWListener?
    let root: URL
    init(root: URL) { self.root = root }
    func start(ready: @escaping (Error?) -> Void) throws {
        let parameters = NWParameters.tcp
        parameters.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: 47983)
        let server = try NWListener(using: parameters)
        listener = server
        server.stateUpdateHandler = { state in
            if case .ready = state { DispatchQueue.main.async { ready(nil) } }
            if case .failed(let error) = state { DispatchQueue.main.async { ready(error) } }
        }
        server.newConnectionHandler = { [weak self] connection in
            guard let self = self else { return }
            connection.start(queue: .global())
            self.receive(connection, accumulated: Data())
        }
        server.start(queue: .global())
    }
    private func receive(_ connection: NWConnection, accumulated: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 16384) { [weak self] data, _, complete, error in
            guard let self = self else { connection.cancel(); return }
            var bytes = accumulated; bytes.append(data ?? Data())
            guard bytes.count <= 16384, error == nil else { connection.cancel(); return }
            if let request = String(data: bytes, encoding: .utf8), request.contains("\r\n\r\n") {
                let (status,mime,body) = HTTPResource.resolve(request, root: self.root)
                let csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self' https://*.supabase.co; object-src 'none'; frame-src 'none'; base-uri 'none'"
                var output = Data("HTTP/1.1 \(status) Response\r\nContent-Type: \(mime)\r\nContent-Length: \(body.count)\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: \(csp)\r\n\r\n".utf8)
                output.append(body)
                connection.send(content: output, completion: .contentProcessed { _ in connection.cancel() })
            } else if !complete { self.receive(connection, accumulated: bytes) } else { connection.cancel() }
        }
    }
}
