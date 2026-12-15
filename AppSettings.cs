using System;
using System.IO;
using System.Text.Json;

namespace keyvis
{
    public class AppSettings
    {
        public string? DefaultProfilePath { get; set; }
    }

    public sealed record StartupProfileResult(
        KeyboardProfile Profile,
        string? SourcePath,
        string? StatusMessage,
        bool CanResetDefault);

    public sealed class AppSettingsStore
    {
        public const string SettingsFileName = "settings.json";
        public const string DefaultProfileFileName = "default-profile.json";

        private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

        public string PortableDirectory { get; }
        public string FallbackDirectory { get; }
        public string PortableSettingsPath { get; }
        public string FallbackSettingsPath { get; }
        public string PortableDefaultProfilePath { get; }

        public AppSettingsStore(string? portableDirectory = null, string? fallbackDirectory = null)
        {
            PortableDirectory = Path.GetFullPath(portableDirectory ?? AppContext.BaseDirectory);
            FallbackDirectory = Path.GetFullPath(
                fallbackDirectory
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "keyvis"));

            PortableSettingsPath = Path.Combine(PortableDirectory, SettingsFileName);
            FallbackSettingsPath = Path.Combine(FallbackDirectory, SettingsFileName);
            PortableDefaultProfilePath = Path.Combine(PortableDirectory, DefaultProfileFileName);
        }

        public (AppSettings Settings, string SourceDirectory, bool Exists) LoadWithSource()
        {
            if (File.Exists(PortableSettingsPath))
                return (ReadSettingsFile(PortableSettingsPath), PortableDirectory, true);

            if (File.Exists(FallbackSettingsPath))
                return (ReadSettingsFile(FallbackSettingsPath), FallbackDirectory, true);

            return (new AppSettings(), PortableDirectory, false);
        }

        public AppSettings Load() => LoadWithSource().Settings;

        public string Save(AppSettings settings)
        {
            try
            {
                WriteSettingsFile(PortableDirectory, settings);
                return PortableDirectory;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                WriteSettingsFile(FallbackDirectory, settings);
                return FallbackDirectory;
            }
        }

        public (string ResolvedProfilePath, string StatusMessage) SetDefaultProfile(
            AppSettings settings,
            KeyboardProfile currentProfile,
            string? existingProfilePath)
        {
            if (!string.IsNullOrWhiteSpace(existingProfilePath) && File.Exists(existingProfilePath))
            {
                string fullExistingPath = Path.GetFullPath(existingProfilePath);
                string targetDir = SaveWithPortablePath(settings, fullExistingPath);
                string resolved = ResolveProfilePath(settings.DefaultProfilePath!, targetDir);
                return (resolved, $"Default set: {Path.GetFileName(fullExistingPath)}");
            }

            try
            {
                string portableProfilePath = Path.Combine(PortableDirectory, DefaultProfileFileName);
                currentProfile.SaveToFile(portableProfilePath);
                settings.DefaultProfilePath = DefaultProfileFileName;
                WriteSettingsFile(PortableDirectory, settings);
                return (portableProfilePath, $"Default set: {DefaultProfileFileName}");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                string fallbackProfilePath = Path.Combine(FallbackDirectory, DefaultProfileFileName);
                currentProfile.SaveToFile(fallbackProfilePath);
                settings.DefaultProfilePath = DefaultProfileFileName;
                WriteSettingsFile(FallbackDirectory, settings);
                return (fallbackProfilePath, $"Default set: {DefaultProfileFileName}");
            }
        }

        public void ResetDefault(AppSettings settings)
        {
            settings.DefaultProfilePath = null;
            Save(settings);

            if (File.Exists(FallbackSettingsPath))
            {
                try
                {
                    WriteSettingsFile(FallbackDirectory, settings);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    // Best effort if fallback was created earlier
                }
            }
        }

        public static string? ExtractCliProfilePath(string[]? args)
        {
            if (args == null || args.Length == 0)
                return null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                    continue;

                if (arg.Equals("--profile", StringComparison.OrdinalIgnoreCase)
                    || arg.Equals("-p", StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1 < args.Length ? args[i + 1] : null;
                }

                const string prefix = "--profile=";
                if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return arg[prefix.Length..];

                if (!arg.StartsWith("-", StringComparison.Ordinal))
                    return arg;
            }

            return null;
        }

        public StartupProfileResult ResolveStartupProfile(string[]? args)
        {
            var (settings, settingsDir, settingsExists) = LoadWithSource();
            bool hasCustomDefault = !string.IsNullOrWhiteSpace(settings.DefaultProfilePath);

            // 1. Explicit command-line profile override
            string? cliPath = ExtractCliProfilePath(args);
            if (!string.IsNullOrWhiteSpace(cliPath))
            {
                string fullCliPath = Path.GetFullPath(cliPath);
                var (cliProfile, cliError) = KeyboardProfile.LoadFromFile(fullCliPath);
                if (cliProfile != null)
                {
                    return new StartupProfileResult(
                        cliProfile,
                        fullCliPath,
                        $"Loaded: {Path.GetFileName(fullCliPath)}",
                        hasCustomDefault);
                }

                var fallback = ResolveConfiguredOrBuiltIn(settings, settingsDir, settingsExists, hasCustomDefault);
                return fallback with { StatusMessage = cliError ?? "Failed to load profile from command-line argument" };
            }

            return ResolveConfiguredOrBuiltIn(settings, settingsDir, settingsExists, hasCustomDefault);
        }

        private StartupProfileResult ResolveConfiguredOrBuiltIn(
            AppSettings settings,
            string settingsDir,
            bool settingsExists,
            bool hasCustomDefault)
        {
            // 2. Configured default profile path in settings.json (relative to settingsDir or rooted)
            if (hasCustomDefault)
            {
                string resolvedPath = ResolveProfilePath(settings.DefaultProfilePath!, settingsDir);
                var (profile, _) = KeyboardProfile.LoadFromFile(resolvedPath);
                if (profile != null)
                {
                    return new StartupProfileResult(
                        profile,
                        resolvedPath,
                        $"Default: {Path.GetFileName(resolvedPath)}",
                        true);
                }

                return new StartupProfileResult(
                    KeyboardProfile.CreateDefault(),
                    null,
                    "Default profile missing/invalid; using built-in 75%",
                    true);
            }

            // 3. First-run portable default-profile.json next to executable (only before settings.json exists)
            if (!settingsExists && File.Exists(PortableDefaultProfilePath))
            {
                var (portableProfile, _) = KeyboardProfile.LoadFromFile(PortableDefaultProfilePath);
                if (portableProfile != null)
                {
                    return new StartupProfileResult(
                        portableProfile,
                        PortableDefaultProfilePath,
                        $"Default: {DefaultProfileFileName}",
                        true);
                }
            }

            // 4. Built-in 75% ANSI fallback
            return new StartupProfileResult(
                KeyboardProfile.CreateDefault(),
                null,
                null,
                false);
        }

        private string SaveWithPortablePath(AppSettings settings, string fullProfilePath)
        {
            try
            {
                settings.DefaultProfilePath = ToStoredProfilePath(fullProfilePath, PortableDirectory);
                WriteSettingsFile(PortableDirectory, settings);
                return PortableDirectory;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                settings.DefaultProfilePath = ToStoredProfilePath(fullProfilePath, FallbackDirectory);
                WriteSettingsFile(FallbackDirectory, settings);
                return FallbackDirectory;
            }
        }

        private static string ToStoredProfilePath(string fullProfilePath, string baseDirectory)
        {
            string normalizedBase = Path.GetFullPath(baseDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string normalizedTarget = Path.GetFullPath(fullProfilePath);

            if (normalizedTarget.StartsWith(normalizedBase, StringComparison.OrdinalIgnoreCase))
                return Path.GetRelativePath(normalizedBase, normalizedTarget);

            return normalizedTarget;
        }

        private static string ResolveProfilePath(string configuredPath, string baseDirectory)
        {
            return Path.IsPathRooted(configuredPath)
                ? Path.GetFullPath(configuredPath)
                : Path.GetFullPath(Path.Combine(baseDirectory, configuredPath));
        }

        private static AppSettings ReadSettingsFile(string path)
        {
            try
            {
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return new AppSettings();
            }
        }

        private static void WriteSettingsFile(string directory, AppSettings settings)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, SettingsFileName);
            string json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(path, json);
        }
    }
}
