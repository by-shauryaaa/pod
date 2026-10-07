using System;
using System.IO;
using System.Text.Json;

namespace AgyPet.Config;

public class AppConfigData
{
    public double Left { get; set; } = -1;
    public double Top { get; set; } = -1;
}

public static class PetConfig
{
    private static string GetConfigPath()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "AgyPet", "config.json");
    }

    public static AppConfigData Load()
    {
        try
        {
            string path = GetConfigPath();
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<AppConfigData>(json);
                if (data != null) return data;
            }
        }
        catch
        {
            // fallback
        }
        return new AppConfigData();
    }

    public static void Save(double left, double top)
    {
        try
        {
            string path = GetConfigPath();
            string dir = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var data = new AppConfigData { Left = left, Top = top };
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch
        {
            // fallback
        }
    }
}
