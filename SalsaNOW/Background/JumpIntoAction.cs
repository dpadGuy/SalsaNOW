using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SalsaNOW
{
    // Starts the Jump into action target after SalsaNOW has finished setup.
    // ShellExecute so .exe, .lnk, .url, and steam://run go through Windows.
    // Do not use StartClean. steam:// must reach SalsaSteam or Steam with its own environment.
    internal static class JumpIntoAction
    {
        private const string ConfigPath = @"I:\Apps\SalsaNOW\SalsaNOWSettings.json";

        public static async Task StartAsync()
        {
            try
            {
                if (!File.Exists(ConfigPath))
                    return;

                JumpSettings settings = JsonConvert.DeserializeObject<JumpSettings>(File.ReadAllText(ConfigPath));
                if (settings == null || settings.JumpIntoAction != true)
                    return;

                if (IsSteam(settings))
                {
                    await StartSteamGameAsync(settings);
                    return;
                }

                await StartProgramAsync(settings.JumpIntoActionPath);
            }
            catch (Exception ex)
            {
                SalsaLogger.Error("Jump into action failed: " + ex.Message);
            }
        }

        private static async Task StartSteamGameAsync(JumpSettings settings)
        {
            string run = (settings.JumpIntoActionSteamRun ?? "").Trim();
            if (run.Length == 0)
            {
                string id = (settings.JumpIntoActionSteamId ?? "").Trim();
                if (id.Length > 0)
                    run = "steam://run/" + id;
            }

            if (run.Length == 0)
            {
                SalsaLogger.Warn("Jump into action is on, but no Steam game is selected.");
                return;
            }

            await RunSteamProtocolAsync(run);
        }

        private static async Task StartProgramAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                SalsaLogger.Warn(string.IsNullOrWhiteSpace(path)
                    ? "Jump into action is on, but no program is selected."
                    : "Jump into action program was not found: " + path);
                return;
            }

            if (TargetsSteamProtocol(path))
            {
                await RunSteamProtocolAsync(path);
                return;
            }

            var start = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            };

            string extension = Path.GetExtension(path);
            bool shortcut = extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                            extension.Equals(".url", StringComparison.OrdinalIgnoreCase);
            if (!shortcut)
            {
                string folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder))
                    start.WorkingDirectory = folder;
            }

            Process.Start(start);
            SalsaLogger.Info("Jump into action started " + path + ".");
        }

        // SalsaSteam needs longer before it accepts steam://. Normal Steam only needs a short pause.
        private static async Task RunSteamProtocolAsync(string target)
        {
            if (SalsaSteamIsPresent())
            {
                SalsaLogger.Info("SalsaSteam is present. Waiting 5 seconds before " + target + ".");
                await Task.Delay(TimeSpan.FromSeconds(5));
            }
            else if (NormalSteamIsPresent())
            {
                SalsaLogger.Info("Steam is present. Waiting 2 seconds before " + target + ".");
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            else
            {
                SalsaLogger.Warn("Steam was not found. Starting " + target + " anyway.");
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
            SalsaLogger.Info("Jump into action started " + target + ".");
        }

        private static bool TargetsSteamProtocol(string path)
        {
            if (path.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                return true;

            if (!path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                string text = File.ReadAllText(path);
                return text.IndexOf("steam://", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool SalsaSteamIsPresent()
        {
            if (SalsaSettings.SalsaSteam)
                return true;

            if (RegistryContains(Registry.CurrentUser, @"Software\Classes\steam\Shell\Open\Command", null, "SalsaSteam"))
                return true;

            if (RegistryContains(Registry.LocalMachine, @"Software\Classes\steam\Shell\Open\Command", null, "SalsaSteam"))
                return true;

            if (RegistryContains(Registry.CurrentUser, @"Software\Valve\Steam", "SteamExe", "SalsaSteam"))
                return true;

            return AnyProcess("SalsaSteam", "SalsaSteamStartup");
        }

        private static bool NormalSteamIsPresent()
        {
            if (AnyProcess("steam"))
                return true;

            return File.Exists(@"C:\Program Files (x86)\Steam\steam.exe");
        }

        private static bool RegistryContains(RegistryKey hive, string subKey, string valueName, string text)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(subKey))
                {
                    object value = key?.GetValue(valueName ?? "");
                    string textValue = value as string;
                    return textValue != null && textValue.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool AnyProcess(params string[] names)
        {
            foreach (string name in names)
            {
                Process[] found = Process.GetProcessesByName(name);
                try
                {
                    if (found.Length > 0)
                        return true;
                }
                finally
                {
                    foreach (Process process in found)
                        process.Dispose();
                }
            }

            return false;
        }

        private static bool IsSteam(JumpSettings settings)
        {
            return string.Equals(settings.JumpIntoActionKind, "steam", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class JumpSettings
        {
            [JsonProperty("jumpIntoAction")]
            public bool? JumpIntoAction { get; set; }

            [JsonProperty("jumpIntoActionKind")]
            public string JumpIntoActionKind { get; set; }

            [JsonProperty("jumpIntoActionPath")]
            public string JumpIntoActionPath { get; set; }

            [JsonProperty("jumpIntoActionSteamId")]
            public string JumpIntoActionSteamId { get; set; }

            [JsonProperty("jumpIntoActionSteamRun")]
            public string JumpIntoActionSteamRun { get; set; }
        }
    }
}
