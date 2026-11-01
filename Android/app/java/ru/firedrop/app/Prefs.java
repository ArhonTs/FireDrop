package ru.firedrop.app;

import android.content.Context;
import android.content.SharedPreferences;
import android.os.Build;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

public final class Prefs {
    private static final String FILE = "firedrop";

    private final SharedPreferences prefs;

    public Prefs(Context context) {
        prefs = context.getApplicationContext().getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }

    public String deviceName() {
        String value = prefs.getString("deviceName", null);
        if (value == null || value.trim().isEmpty()) {
            String model = Build.MODEL == null ? L10n.s("disc.phone.default") : Build.MODEL.trim();
            return model;
        }
        return value;
    }

    public void setDeviceName(String value) {
        prefs.edit().putString("deviceName", value == null ? "" : value.trim()).apply();
    }

    public int port() {
        return prefs.getInt("port", 47820);
    }

    public void setPort(int value) {
        prefs.edit().putInt("port", value).apply();
    }

    public String lastHost() {
        return prefs.getString("lastHost", "");
    }

    public int lastPort() {
        return prefs.getInt("lastPort", 47820);
    }

    public String lastPin() {
        return prefs.getString("lastPin", "");
    }

    /** Language preference: "auto" (system), "ru" or "en". */
    public String language() {
        return prefs.getString("language", "auto");
    }

    public void setLanguage(String value) {
        prefs.edit().putString("language", value == null ? "auto" : value).apply();
    }

    public void setLastTarget(String host, int port) {
        prefs.edit().putString("lastHost", host).putInt("lastPort", port).apply();
    }

    public void setLastPin(String pin) {
        prefs.edit().putString("lastPin", pin).apply();
    }

    public List<FavoriteDevice> favoriteDevices() {
        List<FavoriteDevice> result = new ArrayList<>();
        try {
            JSONArray stored = new JSONArray(prefs.getString("favoriteDevices", "[]"));
            for (int i = 0; i < stored.length() && result.size() < 20; i++) {
                JSONObject item = stored.optJSONObject(i);
                if (item == null) continue;
                String host = item.optString("host", "").trim();
                int port = item.optInt("port", 47820);
                if (host.isEmpty() || port < 1024 || port > 65535) continue;
                String name = item.optString("name", host).trim();
                result.add(new FavoriteDevice(name.isEmpty() ? host : name, host, port));
            }
        } catch (Exception ignored) {
        }
        return result;
    }

    public boolean toggleFavorite(String name, String host, int port) {
        List<FavoriteDevice> devices = favoriteDevices();
        boolean added = true;
        for (int i = 0; i < devices.size(); i++) {
            FavoriteDevice item = devices.get(i);
            if (item.host.equalsIgnoreCase(host) && item.port == port) {
                devices.remove(i);
                added = false;
                break;
            }
        }
        if (added) devices.add(0, new FavoriteDevice(name, host, port));
        saveFavorites(devices);
        return added;
    }

    public void removeFavorite(String host, int port) {
        List<FavoriteDevice> devices = favoriteDevices();
        for (int i = 0; i < devices.size(); i++) {
            FavoriteDevice item = devices.get(i);
            if (item.host.equalsIgnoreCase(host) && item.port == port) {
                devices.remove(i);
                break;
            }
        }
        saveFavorites(devices);
    }

    private void saveFavorites(List<FavoriteDevice> devices) {
        JSONArray stored = new JSONArray();
        try {
            for (int i = 0; i < devices.size() && i < 20; i++) {
                FavoriteDevice device = devices.get(i);
                JSONObject item = new JSONObject();
                item.put("name", device.name);
                item.put("host", device.host);
                item.put("port", device.port);
                stored.put(item);
            }
        } catch (Exception ignored) {
        }
        prefs.edit().putString("favoriteDevices", stored.toString()).apply();
    }
}
