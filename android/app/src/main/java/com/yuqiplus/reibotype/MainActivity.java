package com.yuqiplus.reibotype;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.ContentResolver;
import android.content.Intent;
import android.content.pm.ApplicationInfo;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.Toast;
import android.window.OnBackInvokedDispatcher;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;

public final class MainActivity extends Activity {
    private static final int IMPORT_DOCUMENT = 1;
    private static final int SAVE_TEMPLATE = 2;

    private WebView web;
    private BundledSite site;
    private ValueCallback<Uri[]> fileSelection;
    private String templatePath;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null) templatePath = state.getString("templatePath");
        site = new BundledSite(getAssets());
        web = new WebView(this);
        web.setBackgroundColor(getColor(R.color.canvas));
        WebView.setWebContentsDebuggingEnabled((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0);
        WebSettings settings = web.getSettings();
        // Only our bundled Vue application can navigate the main frame.
        //noinspection SetJavaScriptEnabled
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowContentAccess(false);
        settings.setAllowFileAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);

        web.setWebViewClient(new SiteClient());
        web.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback,
                                             FileChooserParams params) {
                finishSelection(null);
                fileSelection = callback;
                Intent open = new Intent(Intent.ACTION_OPEN_DOCUMENT)
                        .addCategory(Intent.CATEGORY_OPENABLE)
                        .setType("*/*")
                        .putExtra(Intent.EXTRA_MIME_TYPES, new String[]{"text/plain", "application/json"});
                if (!launchPicker(open, IMPORT_DOCUMENT)) finishSelection(null);
                return true;
            }
        });
        web.setDownloadListener((url, userAgent, disposition, type, length) ->
                handleAssetLink(Uri.parse(url)));

        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(getColor(R.color.forest));
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((view, insets) -> {
                Insets area = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout()
                        | WindowInsets.Type.ime());
                view.setPadding(area.left, area.top, area.right, area.bottom);
                return WindowInsets.CONSUMED;
            });
        }
        root.addView(web);
        setContentView(root);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                    OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::navigateBack);
        }
        web.loadUrl(BundledSite.INDEX);
    }

    private final class SiteClient extends WebViewClient {
        @Override
        public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
            Uri uri = request.getUrl();
            if (BundledSite.HOST.equalsIgnoreCase(uri.getHost())) return site.response(uri);
            return null;
        }

        @Override
        public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            if (!request.isForMainFrame()) return true;
            Uri uri = request.getUrl();
            if (BundledSite.INDEX.equals(uri.toString())) return false;
            handleAssetLink(uri);
            return true;
        }

        @Override
        public void onPageFinished(WebView view, String url) {
            if (!BundledSite.INDEX.equals(url)) return;
            view.evaluateJavascript("typeof Intl.Segmenter === 'function' && typeof Object.hasOwn === 'function'"
                    + " && typeof DecompressionStream === 'function' && typeof AbortSignal.timeout === 'function'",
                    result -> {
                        if ("false".equals(result) && !isFinishing() && !isDestroyed()) {
                            new AlertDialog.Builder(MainActivity.this).setMessage(R.string.update_webview)
                                    .setPositiveButton(android.R.string.ok, (dialog, button) -> finish()).show();
                        }
                    });
        }
    }

    private void handleAssetLink(Uri uri) {
        String path = BundledSite.assetPath(uri);
        if (path == null) return;
        // Vite appends a content hash to these bundled filenames.
        if (path.startsWith("assets/material-template-") && path.endsWith(".json")) {
            if (templatePath != null) return;
            templatePath = path;
            Intent create = new Intent(Intent.ACTION_CREATE_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE)
                    .setType("application/json")
                    .putExtra(Intent.EXTRA_TITLE, "material-template.json");
            if (!launchPicker(create, SAVE_TEMPLATE)) templatePath = null;
        } else if (path.endsWith(".txt")) {
            if (path.startsWith("assets/Pinyin.LICENSE-")) showLicense(path, R.string.pinyin_license);
            if (path.startsWith("assets/JapaneseReadings.LICENSE-")) showLicense(path, R.string.japanese_license);
        }
    }

    private void showLicense(String path, int title) {
        try (BufferedReader reader = new BufferedReader(new InputStreamReader(site.open(path), StandardCharsets.UTF_8))) {
            StringBuilder text = new StringBuilder();
            String line;
            while ((line = reader.readLine()) != null) text.append(line).append('\n');
            new AlertDialog.Builder(this).setTitle(title).setMessage(text)
                    .setPositiveButton(android.R.string.ok, null).show();
        } catch (IOException e) {
            toast(R.string.read_failed);
        }
    }

    private boolean launchPicker(Intent intent, int requestCode) {
        try {
            startActivityForResult(intent, requestCode);
            return true;
        } catch (ActivityNotFoundException e) {
            toast(R.string.picker_unavailable);
            return false;
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        Uri uri = resultCode == RESULT_OK && data != null ? data.getData() : null;
        if (uri != null && !ContentResolver.SCHEME_CONTENT.equals(uri.getScheme())) uri = null;
        if (requestCode == IMPORT_DOCUMENT) {
            finishSelection(uri);
        } else if (requestCode == SAVE_TEMPLATE) {
            String path = templatePath;
            templatePath = null;
            if (uri != null && path != null) writeTemplate(path, uri);
        }
    }

    private void finishSelection(Uri uri) {
        if (fileSelection == null) return;
        ValueCallback<Uri[]> callback = fileSelection;
        fileSelection = null;
        callback.onReceiveValue(uri == null ? null : new Uri[]{uri});
    }

    private void writeTemplate(String path, Uri destination) {
        new Thread(() -> {
            try (InputStream input = site.open(path);
                 OutputStream output = getContentResolver().openOutputStream(destination, "wt")) {
                if (output == null) throw new IOException("No output stream");
                byte[] buffer = new byte[4096];
                int count;
                while ((count = input.read(buffer)) != -1) output.write(buffer, 0, count);
            } catch (IOException | SecurityException e) {
                runOnUiThread(() -> toast(R.string.save_failed));
                return;
            }
            runOnUiThread(() -> toast(R.string.template_saved));
        }, "ReiboType-template").start();
    }

    private void toast(int message) {
        Toast.makeText(getApplicationContext(), message, Toast.LENGTH_SHORT).show();
    }

    private void navigateBack() {
        web.evaluateJavascript("typeof window.reiboTypeBack === 'function' && window.reiboTypeBack() === true",
                handled -> {
                    if (!"true".equals(handled)) finish();
                });
    }

    @Override
    @SuppressLint("GestureBackNavigation") // API 26–32 fallback; API 33+ uses the dispatcher in onCreate.
    public void onBackPressed() {
        navigateBack();
    }

    @Override
    protected void onSaveInstanceState(Bundle outState) {
        super.onSaveInstanceState(outState);
        outState.putString("templatePath", templatePath);
    }

    @Override
    protected void onDestroy() {
        finishSelection(null);
        ((ViewGroup) web.getParent()).removeView(web);
        web.destroy();
        super.onDestroy();
    }
}
