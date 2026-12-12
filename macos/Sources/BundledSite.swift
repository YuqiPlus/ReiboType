import Foundation
import WebKit

/// A fixed origin keeps WebKit's preferences and material library when the app moves or updates.
final class BundledSite: NSObject, WKURLSchemeHandler {
    static let scheme = "reibotype"
    static let index = URL(string: "reibotype://app/index.html")!
    private let root: URL

    init(root: URL) {
        self.root = root.standardizedFileURL.resolvingSymlinksInPath()
    }

    func file(for url: URL) -> URL? {
        guard url.scheme == Self.scheme, url.host == "app", url.port == nil,
              url.user == nil, url.password == nil else { return nil }
        let path = url.pathComponents.dropFirst()
        guard !path.isEmpty, !path.contains(".."), !path.contains(".") else { return nil }
        let file = root.appendingPathComponent(path.joined(separator: "/"))
            .standardizedFileURL.resolvingSymlinksInPath()
        guard file.path.hasPrefix(root.path + "/") else { return nil }
        return file
    }

    private static let contentTypes = [
        "html": "text/html; charset=utf-8",
        "js": "text/javascript; charset=utf-8",
        "css": "text/css; charset=utf-8",
        "json": "application/json; charset=utf-8",
        "txt": "text/plain; charset=utf-8",
        "ico": "image/x-icon",
        "png": "image/png",
        "gz": "application/gzip"
    ]

    func webView(_ webView: WKWebView, start task: WKURLSchemeTask) {
        guard let url = task.request.url, let file = file(for: url) else {
            task.didFailWithError(URLError(.badURL))
            return
        }
        do {
            let data = try Data(contentsOf: file, options: .mappedIfSafe)
            let type = Self.contentTypes[file.pathExtension] ?? "application/octet-stream"
            let response = HTTPURLResponse(url: url, statusCode: 200, httpVersion: "HTTP/1.1",
                                           headerFields: ["Content-Type": type])!
            task.didReceive(response)
            task.didReceive(data)
            task.didFinish()
        } catch {
            task.didFailWithError(error)
        }
    }

    // All callbacks finish synchronously in start, so there is no pending work to cancel.
    func webView(_ webView: WKWebView, stop task: WKURLSchemeTask) {}
}
