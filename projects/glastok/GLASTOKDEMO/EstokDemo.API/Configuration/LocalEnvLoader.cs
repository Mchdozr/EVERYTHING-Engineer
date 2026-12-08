namespace EstokDemo.API.Configuration;

/// <summary>
/// Visual Studio / dotnet run .env dosyasini otomatik okumaz; Development'ta GLASTOKDEMO/.env yukler.
/// Docker zaten env_file ile gecirir — mevcut ortam degiskenleri ezilmez.
/// </summary>
internal static class LocalEnvLoader
{
    internal static void LoadFromAncestorDirectories(string startDirectory, int maxLevels = 6)
    {
        var dir = new DirectoryInfo(startDirectory);
        for (var i = 0; i < maxLevels && dir != null; i++, dir = dir.Parent)
        {
            var envPath = Path.Combine(dir.FullName, ".env");
            if (!File.Exists(envPath))
                continue;

            ApplyEnvFile(envPath);
            return;
        }
    }

    private static void ApplyEnvFile(string path)
    {
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            var key = line[..eq].Trim();
            if (key.Length == 0)
                continue;

            var value = line[(eq + 1)..].Trim();
            if ((value.StartsWith('"') && value.EndsWith('"')) || (value.StartsWith('\'') && value.EndsWith('\'')))
                value = value[1..^1];

            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
