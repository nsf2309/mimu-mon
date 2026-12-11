import Foundation
import MimuMonCore

var config = AppConfig.loadOrCreate()
config.normalize()

let server = HttpServer(config: config)
do {
    try server.start()
    fputs("mimu-mon listening on \(config.bind):\(config.port)\n", stderr)
} catch {
    fputs("failed to start: \(error)\n", stderr)
    exit(1)
}

RunLoop.main.run()
