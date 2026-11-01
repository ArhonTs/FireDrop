namespace FireDrop.Core;

/// <summary>A remembered recipient. The short-lived receive PIN is deliberately not stored.</summary>
public sealed record FavoriteDevice(string Name, string Host, int Port)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Endpoint => $"{Host}:{Port}";
}
