using System.Text.Json;

namespace Homely.Client.Shared.Config;

public sealed class AppSettings
{
    public string BackendUrl { get; set; } = "http://localhost:5000";
    public string CaServiceUrl { get; set; } = "http://localhost:5050";
}

public static class AppConfig
{
    private static AppSettings? _cached;

    public static AppSettings Current => _cached ??= Load();

    public static string BackendUrl => Current.BackendUrl.TrimEnd('/');
    public static string CaServiceUrl => Current.CaServiceUrl.TrimEnd('/');

    private static AppSettings Load()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var cfg = JsonSerializer.Deserialize<AppSettings>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (cfg != null) return cfg;
            }
        }
        catch
        {
            // Fallback to default settings if appsettings.json is unreadable
        }
        return new AppSettings();
    }
}
