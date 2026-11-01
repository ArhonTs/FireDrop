package ru.firedrop.app;

/** A remembered recipient. Receive PINs and access tokens are never part of a favorite. */
public final class FavoriteDevice {
    public final String name;
    public final String host;
    public final int port;

    public FavoriteDevice(String name, String host, int port) {
        this.name = name;
        this.host = host;
        this.port = port;
    }

    public String endpoint() {
        return host + ":" + port;
    }
}
