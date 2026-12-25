using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using NINAH.ScenarioKit.Shared;

namespace NINAH.ScenarioEngine
{
    public class PackRegistry
    {
        public string PacksDirectory { get; }
        public List<ScenarioPackBundle> LoadedPacks { get; } = new();

        public PackRegistry()
        {
            PacksDirectory = Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "ScenarioPacks");
        }

        public void ReloadAll()
        {
            LoadedPacks.Clear();
            Directory.CreateDirectory(PacksDirectory);

            foreach (var dir in Directory.GetDirectories(PacksDirectory))
            {
                string manifestPath = Path.Combine(dir, "pack.json");
                if (!File.Exists(manifestPath)) continue;

                try
                {
                    var bundle = ScenarioPackBundle.LoadFromDirectory(dir);
                    var issues = PackValidator.Validate(bundle);
                    int errors = issues.Count(i => i.Severity == "error");
                    if (errors > 0)
                    {
                        MelonLogger.Warning($"[ScenarioEngine] Pack '{bundle.Manifest.Id}' has {errors} validation error(s):");
                        foreach (var iss in issues.Where(i => i.Severity == "error"))
                            MelonLogger.Warning($"  - [{iss.Scope}] {iss.Message}");
                        continue;
                    }
                    LoadedPacks.Add(bundle);
                    MelonLogger.Msg($"[ScenarioEngine] Loaded pack '{bundle.Manifest.Name}' ({bundle.Manifest.Id} v{bundle.Manifest.Version}) by {bundle.Manifest.Author} | Characters={bundle.Characters.Characters.Count}");
                }
                catch (Exception ex)
                {
                    MelonLogger.Error($"[ScenarioEngine] Failed loading pack at '{dir}': {ex.Message}");
                }
            }

            LoadedPacks.Sort((a, b) => (b.Manifest.Trigger?.Priority ?? 0).CompareTo(a.Manifest.Trigger?.Priority ?? 0));
        }

        public ScenarioPackBundle PickPackForNight(int night, HashSet<string> alreadyTriggeredPackIds)
        {
            foreach (var pack in LoadedPacks)
            {
                if (alreadyTriggeredPackIds.Contains(pack.Manifest.Id)) continue;
                var trig = pack.Manifest.Trigger ?? new TriggerConfig();
                if (trig.Mode == "first_guest_night" && trig.Night == night)
                    return pack;
                if (trig.Mode == "any_night_first_guest" && night >= trig.Night)
                    return pack;
            }
            return null;
        }

        public ScenarioPackBundle GetDefaultPack() => LoadedPacks.FirstOrDefault();
    }
}
