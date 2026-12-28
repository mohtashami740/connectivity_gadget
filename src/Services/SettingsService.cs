using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConnectivityGadget.Models;

namespace ConnectivityGadget.Services
{
    public class AppConfig
    {
        public double WindowLeft { get; set; } = 100;
        public double WindowTop { get; set; } = 100;
        public double WindowWidth { get; set; } = 340;
        public bool Topmost { get; set; } = false;

        /// <summary>Show the per-target interval countdown line on the gadget
        /// (global option, default off).</summary>
        public bool ShowIntervalCountdown { get; set; } = false;

        /// <summary>Write the diagnostics log (gadget.log). Default off.</summary>
        public bool EnableDiagnosticLog { get; set; } = false;

        /// <summary>New-style target definitions (address, mode, interval, window).
        /// Null means "never saved" (first run or a pre-1.5 settings file);
        /// an empty list means the user removed every target.</summary>
        public List<TargetConfig>? TargetList { get; set; }

        /// <summary>Legacy plain-string target list, kept only so old settings files
        /// still load. It is no longer written by new versions.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Targets { get; set; }

        /// <summary>Returns the effective targets: the saved list if present (even
        /// if empty), otherwise the migrated legacy list, otherwise the defaults.</summary>
        public List<TargetConfig> GetEffectiveTargets()
        {
            if (TargetList != null)
            {
                return TargetList;
            }
            if (Targets != null && Targets.Count > 0)
            {
                return Targets.Select(t => new TargetConfig { Address = t }).ToList();
            }
            return new List<TargetConfig>
            {
                new() { Address = "8.8.8.8" },
                new() { Address = "1.1.1.1" },
            };
        }
    }

    public class SettingsService
    {
        private readonly string _filePath;

        public SettingsService()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "ConnectivityGadget");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "settings.json");
        }

        /// <summary>Full path of settings.json.</summary>
        public string FilePath => _filePath;

        public AppConfig Load()
        {
            if (!File.Exists(_filePath))
            {
                return new AppConfig();
            }
            try
            {
                string json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
            }
            catch
            {
                return new AppConfig();
            }
        }

        public void Save(AppConfig config)
        {
            // Persist only the new format; drop the legacy list.
            config.Targets = null;
            string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }
    }
}
