package com.yuqiplus.reibotype;

import android.content.res.AssetManager;
import android.net.Uri;
import android.webkit.WebResourceResponse;

import java.io.IOException;
import java.io.InputStream;
import java.util.Collections;

/** Serves only files packaged in assets/site at a stable origin for IndexedDB and Web Crypto. */
final class BundledSite {
    static final String HOST = "appassets.androidplatform.net";
    static final String INDEX = "https://" + HOST + "/index.html";

    private final AssetManager assets;

    BundledSite(AssetManager assets) {
        this.assets = assets;
    }

    static String assetPath(Uri uri) {
        if (!"https".equals(uri.getScheme()) || !HOST.equals(uri.getEncodedAuthority())) return null;
        String path = uri.getPath();
        if (path == null || !path.startsWith("/") || path.indexOf('\\') >= 0 || path.indexOf('\0') >= 0) {
            return null;
        }
        path = path.substring(1);
        for (String segment : path.split("/", -1)) {
            if (segment.isEmpty() || segment.equals(".") || segment.equals("..")) return null;
        }
        return path;
    }

    InputStream open(String path) throws IOException {
        return assets.open("site/" + path, AssetManager.ACCESS_STREAMING);
    }

    WebResourceResponse response(Uri uri) {
        String path = assetPath(uri);
        if (path != null) {
            try {
                String type = mimeType(path);
                String encoding = type.startsWith("text/") || type.endsWith("json") ? "UTF-8" : null;
                return new WebResourceResponse(type, encoding, open(path));
            } catch (IOException ignored) {
                // A missing local URL must never fall through to the network.
            }
        }
        return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", Collections.emptyMap(), null);
    }

    private static String mimeType(String path) {
        if (path.endsWith(".html")) return "text/html";
        if (path.endsWith(".js")) return "text/javascript";
        if (path.endsWith(".css")) return "text/css";
        if (path.endsWith(".json")) return "application/json";
        if (path.endsWith(".txt")) return "text/plain";
        if (path.endsWith(".gz")) return "application/gzip";
        if (path.endsWith(".ico")) return "image/x-icon";
        if (path.endsWith(".png")) return "image/png";
        return "application/octet-stream";
    }
}
