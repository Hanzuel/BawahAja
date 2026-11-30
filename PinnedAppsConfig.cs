using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace BawahSaja;

public sealed class PinnedAppItem
{
    public string Name { get; set; } = string.Empty;
    public string ExePath { get; set; } = string.Empty;
    public string LaunchTarget { get; set; } = string.Empty;
}

public sealed class PinnedAppsSettings
{
    public List<PinnedAppItem> Apps { get; init; } = new();
    public bool AutoHide { get; init; }
}

public static class PinnedAppsConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string GetConfigFilePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string folder = Path.Combine(localAppData, "BawahSaja");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "pinned-apps.json");
    }

    public static PinnedAppsSettings LoadOrCreateDefault()
    {
        string configPath;
        try
        {
            configPath = GetConfigFilePath();
        }
        catch (IOException ex)
        {
            Trace.TraceWarning("Could not access the pinned apps configuration directory: {0}", ex.Message);
            return new PinnedAppsSettings { Apps = GetDefaultApps() };
        }
        catch (UnauthorizedAccessException ex)
        {
            Trace.TraceWarning("Could not access the pinned apps configuration directory: {0}", ex.Message);
            return new PinnedAppsSettings { Apps = GetDefaultApps() };
        }

        if (!File.Exists(configPath))
        {
            var defaults = new PinnedAppsSettings { Apps = GetDefaultApps() };
            try
            {
                Save(defaults, configPath);
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("Could not create the pinned apps configuration: {0}", ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("Could not create the pinned apps configuration: {0}", ex.Message);
            }

            return defaults;
        }

        if (TryLoad(configPath, out PinnedAppsSettings? settings, out string? error))
            return settings!;

        Trace.TraceWarning("Could not load pinned apps configuration: {0}", error);
        return new PinnedAppsSettings { Apps = GetDefaultApps() };
    }

    public static bool TryLoad(string configPath, out PinnedAppsSettings? settings, out string? error)
    {
        settings = null;
        error = null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(configPath));
            JsonElement root = document.RootElement;
            bool autoHide = false;
            JsonElement appsElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                appsElement = root;
            }
            else if (root.ValueKind == JsonValueKind.Object &&
                     TryGetPropertyIgnoreCase(root, "apps", out appsElement))
            {
                if (TryGetPropertyIgnoreCase(root, "autoHide", out JsonElement autoHideElement) &&
                    (autoHideElement.ValueKind == JsonValueKind.True ||
                     autoHideElement.ValueKind == JsonValueKind.False))
                {
                    autoHide = autoHideElement.GetBoolean();
                }
            }
            else
            {
                error = "The configuration must be an app array or an object containing an 'apps' array.";
                return false;
            }

            if (appsElement.ValueKind != JsonValueKind.Array)
            {
                error = "The 'apps' value must be an array.";
                return false;
            }

            List<PinnedAppItem?>? apps = appsElement.Deserialize<List<PinnedAppItem?>>(JsonOptions);
            if (apps is null)
            {
                error = "The 'apps' array could not be read.";
                return false;
            }

            settings = new PinnedAppsSettings
            {
                Apps = apps
                    .Where(item => item is not null &&
                                   !string.IsNullOrWhiteSpace(item.Name) &&
                                   !string.IsNullOrWhiteSpace(item.LaunchTarget))
                    .Select(item => item!)
                    .ToList(),
                AutoHide = autoHide
            };
            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
        catch (IOException ex)
        {
            error = ex.Message;
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void Save(PinnedAppsSettings settings, string? customPath = null)
    {
        string targetPath = customPath ?? GetConfigFilePath();
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(targetPath, json);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement value)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    public static List<PinnedAppItem> GetDefaultApps()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string vsCodePath = Path.Combine(localAppData, @"Programs\Microsoft VS Code\Code.exe");

        return new List<PinnedAppItem>
        {
            new() { Name = "File Explorer", ExePath = @"C:\Windows\explorer.exe", LaunchTarget = @"C:\Windows\explorer.exe" },
            new() { Name = "Microsoft Edge", ExePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", LaunchTarget = "msedge" },
            new() { Name = "Windows Terminal", ExePath = @"C:\Windows\System32\WindowsTerminal.exe", LaunchTarget = "wt.exe" },
            new() { Name = "VS Code", ExePath = vsCodePath, LaunchTarget = "code" },
            new() { Name = "Settings", ExePath = @"C:\Windows\System32\control.exe", LaunchTarget = "ms-settings:" }
        };
    }
}
