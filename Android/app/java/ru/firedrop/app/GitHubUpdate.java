package ru.firedrop.app;

import android.content.Context;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.security.MessageDigest;
import java.util.Locale;

/** GitHub Releases client. Downloads are accepted only after a SHA-256 match. */
public final class GitHubUpdate {
    private static final String LATEST =
            "https://api.github.com/repos/ArhonTs/FireDrop/releases/latest";

    private GitHubUpdate() {
    }

    public static final class Release {
        public String version;
        public String assetName;
        public String downloadUrl;
        public long size;
        public String sha256;
    }

    public interface Progress {
        void changed(long received, long total);
    }

    public static Release check(String currentVersion) throws Exception {
        HttpURLConnection connection = open(LATEST);
        String text;
        try {
            text = readResponse(connection);
        } finally {
            connection.disconnect();
        }

        JSONObject root = new JSONObject(text);
        String tag = root.optString("tag_name", "");
        if (!isNewer(tag, currentVersion)) return null;
        String version = normalizeVersion(tag);
        String assetName = "FireDrop-" + version + ".apk";
        JSONArray assets = root.getJSONArray("assets");
        JSONObject selected = null;
        JSONObject sums = null;
        for (int i = 0; i < assets.length(); i++) {
            JSONObject asset = assets.getJSONObject(i);
            String name = asset.optString("name", "");
            if (assetName.equalsIgnoreCase(name)) selected = asset;
            if ("SHA256SUMS.txt".equalsIgnoreCase(name)) sums = asset;
        }
        if (selected == null) throw new IOException("Release APK is missing");

        String hash = normalizeDigest(selected.optString("digest", ""));
        if (hash == null && sums != null) {
            HttpURLConnection sumsConnection = open(sums.getString("browser_download_url"));
            try {
                hash = findChecksum(readResponse(sumsConnection), assetName);
            } finally {
                sumsConnection.disconnect();
            }
        }
        if (hash == null) throw new IOException("Release checksum is missing");

        Release release = new Release();
        release.version = version;
        release.assetName = assetName;
        release.downloadUrl = selected.getString("browser_download_url");
        release.size = selected.optLong("size", 0);
        release.sha256 = hash;
        return release;
    }

    public static File download(Context context, Release release, Progress listener) throws Exception {
        File folder = new File(context.getCacheDir(), "updates");
        if (!folder.exists() && !folder.mkdirs()) throw new IOException("No update cache");
        File destination = new File(folder, release.assetName);
        File partial = new File(folder, release.assetName + ".download");
        if (partial.exists() && !partial.delete()) throw new IOException("Stale download");

        HttpURLConnection connection = open(release.downloadUrl);
        try {
            int status = connection.getResponseCode();
            if (status >= 400) throw new IOException("Download HTTP " + status);
            MessageDigest digest = MessageDigest.getInstance("SHA-256");
            long received = 0;
            try (InputStream input = connection.getInputStream();
                 FileOutputStream output = new FileOutputStream(partial)) {
                byte[] buffer = new byte[64 * 1024];
                int read;
                while ((read = input.read(buffer)) >= 0) {
                    if (read == 0) continue;
                    output.write(buffer, 0, read);
                    digest.update(buffer, 0, read);
                    received += read;
                    if (listener != null) listener.changed(received, release.size);
                }
                output.getFD().sync();
            }
            if (release.size > 0 && received != release.size) {
                throw new IOException("Unexpected APK size");
            }
            String actual = hex(digest.digest());
            if (!actual.equalsIgnoreCase(release.sha256)) {
                throw new IOException("APK checksum mismatch");
            }
            if (destination.exists() && !destination.delete()) throw new IOException("Old APK is locked");
            if (!partial.renameTo(destination)) throw new IOException("Cannot finalize APK");
            return destination;
        } catch (Exception error) {
            if (partial.exists()) partial.delete();
            throw error;
        } finally {
            connection.disconnect();
        }
    }

    static boolean isNewer(String candidate, String current) {
        int[] left = parseVersion(candidate);
        int[] right = parseVersion(current);
        if (left == null || right == null) return false;
        for (int i = 0; i < 4; i++) {
            if (left[i] != right[i]) return left[i] > right[i];
        }
        return false;
    }

    static String findChecksum(String text, String assetName) {
        String[] lines = text.split("\\r?\\n");
        for (String line : lines) {
            String trimmed = line.trim();
            if (trimmed.isEmpty()) continue;
            String[] parts = trimmed.split("[ \\t]+");
            if (parts.length < 2) continue;
            String name = parts[parts.length - 1];
            if (name.startsWith("*")) name = name.substring(1);
            if (assetName.equalsIgnoreCase(name) && isSha256(parts[0])) {
                return parts[0].toLowerCase(Locale.US);
            }
        }
        return null;
    }

    private static String normalizeVersion(String tag) {
        int[] parts = parseVersion(tag);
        if (parts == null) return tag.startsWith("v") ? tag.substring(1) : tag;
        // Keep a 4th segment when present, otherwise a tag like "v1.2.3.4" would
        // build the asset name "FireDrop-1.2.3.apk" and never match the release.
        if (parts[3] != 0) return parts[0] + "." + parts[1] + "." + parts[2] + "." + parts[3];
        return parts[0] + "." + parts[1] + "." + parts[2];
    }

    private static int[] parseVersion(String text) {
        if (text == null) return null;
        String value = text.trim();
        if (value.startsWith("v") || value.startsWith("V")) value = value.substring(1);
        int suffix = value.indexOf('-');
        if (suffix < 0) suffix = value.indexOf('+');
        if (suffix >= 0) value = value.substring(0, suffix);
        String[] segments = value.split("\\.");
        if (segments.length < 2 || segments.length > 4) return null;
        int[] result = new int[4];
        try {
            for (int i = 0; i < segments.length; i++) {
                if (segments[i].isEmpty()) return null;
                result[i] = Integer.parseInt(segments[i]);
                if (result[i] < 0) return null;
            }
        } catch (NumberFormatException error) {
            return null;
        }
        return result;
    }

    private static String normalizeDigest(String digest) {
        String value = digest.startsWith("sha256:") ? digest.substring(7) : digest;
        return isSha256(value) ? value.toLowerCase(Locale.US) : null;
    }

    private static boolean isSha256(String value) {
        if (value == null || value.length() != 64) return false;
        for (int i = 0; i < value.length(); i++) {
            char c = value.charAt(i);
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) {
                return false;
            }
        }
        return true;
    }

    private static HttpURLConnection open(String url) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        connection.setConnectTimeout(15000);
        connection.setReadTimeout(60000);
        connection.setUseCaches(false);
        connection.setInstanceFollowRedirects(true);
        connection.setRequestProperty("Accept", "application/vnd.github+json");
        connection.setRequestProperty("User-Agent", "FireDrop-Android/" + App.VERSION);
        connection.setRequestProperty("X-GitHub-Api-Version", "2022-11-28");
        return connection;
    }

    private static String readResponse(HttpURLConnection connection) throws IOException {
        int status = connection.getResponseCode();
        InputStream stream = status >= 400 ? connection.getErrorStream() : connection.getInputStream();
        if (stream == null) throw new IOException("HTTP " + status);
        String text;
        try (InputStream input = stream) {
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = input.read(buffer)) >= 0) {
                if (read > 0) output.write(buffer, 0, read);
            }
            text = output.toString("UTF-8");
        }
        if (status >= 400) throw new IOException("GitHub HTTP " + status);
        return text;
    }

    private static String hex(byte[] bytes) {
        StringBuilder result = new StringBuilder(bytes.length * 2);
        for (byte value : bytes) result.append(String.format(Locale.US, "%02x", value & 0xff));
        return result.toString();
    }
}
