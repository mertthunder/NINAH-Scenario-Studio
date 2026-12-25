using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2Cpp_Code.Rooms;
using MelonLoader;
using NINAH.ScenarioKit.Shared;

namespace NINAH.ScenarioEngine
{
    public class RuntimeCharacterState
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public bool IsVisitor { get; set; }
        public bool IsAdmitted { get; set; }
        public bool IsAlive { get; set; } = true;
        public bool WasShotByPlayer { get; set; }
        public bool WasKilledOvernight { get; set; }
        public HashSet<string> CheckedSigns { get; set; } = new();
    }

    public class PackRunState : IConditionContext
    {
        public string PackId { get; set; } = "";
        public int ComboBitmask { get; set; }
        public int Tension { get; set; }
        public string Language { get; set; } = "en";
        public bool SplitRoomLayout { get; set; }
        public bool DoorEncounterCompleted { get; set; }
        public bool OvernightSlaughterOccurred { get; set; }
        public HashSet<string> Flags { get; set; } = new();
        public HashSet<string> AskedTopics { get; set; } = new();
        public Dictionary<string, RuntimeCharacterState> Characters { get; set; } = new();

        private Func<int> _energyProvider;
        private static readonly Random Rng = new();

        public void BindEnergyProvider(Func<int> provider) => _energyProvider = provider;

        public int Energy => _energyProvider != null ? _energyProvider() : 2;
        public int TotalCharacters => Characters.Count;
        public int TotalVisitors => Characters.Values.Count(c => c.IsVisitor);

        public bool IsVisitor(string id) => Characters.TryGetValue(id, out var c) && c.IsVisitor;
        public bool IsAlive(string id) => Characters.TryGetValue(id, out var c) && c.IsAlive;
        public bool IsAdmitted(string id) => Characters.TryGetValue(id, out var c) && c.IsAdmitted;
        public bool WasShot(string id) => Characters.TryGetValue(id, out var c) && c.WasShotByPlayer;
        public bool HasFlag(string flag) => Flags.Contains(flag);
        public bool HasAsked(string topic) => AskedTopics.Contains(topic);

        public void InitializeForPack(ScenarioPackBundle pack, int forcedComboBitmask = -1)
        {
            PackId = pack.Manifest.Id;
            Language = pack.Manifest.DefaultLanguage ?? "en";
            Tension = 0;
            DoorEncounterCompleted = false;
            OvernightSlaughterOccurred = false;
            Flags.Clear();
            AskedTopics.Clear();
            Characters.Clear();

            int count = pack.Characters.Characters.Count;
            int maxCombos = Math.Max(1, 1 << Math.Min(count, 8));

            if (forcedComboBitmask >= 0 && forcedComboBitmask < maxCombos)
            {
                ComboBitmask = forcedComboBitmask;
            }
            else
            {
                ComboBitmask = PickWeightedCombo(pack.Characters.Combinations, maxCombos);
            }

            for (int i = 0; i < count; i++)
            {
                var def = pack.Characters.Characters[i];
                Characters[def.Id] = new RuntimeCharacterState
                {
                    Id = def.Id,
                    DisplayName = def.DisplayName,
                    IsVisitor = (ComboBitmask & (1 << i)) != 0,
                    IsAlive = true
                };
            }
        }

        private static int PickWeightedCombo(List<ComboDef> combos, int maxCombos)
        {
            if (combos == null || combos.Count == 0)
                return Rng.Next(0, maxCombos);

            int totalWeight = 0;
            foreach (var c in combos)
                if (c.Bitmask >= 0 && c.Bitmask < maxCombos && c.Weight > 0)
                    totalWeight += c.Weight;

            if (totalWeight <= 0)
                return Rng.Next(0, maxCombos);

            int roll = Rng.Next(0, totalWeight);
            int acc = 0;
            foreach (var c in combos)
            {
                if (c.Bitmask < 0 || c.Bitmask >= maxCombos || c.Weight <= 0) continue;
                acc += c.Weight;
                if (roll < acc) return c.Bitmask;
            }
            return combos[0].Bitmask;
        }

        public string GetComboCode(ScenarioPackBundle pack)
        {
            var chars = pack.Characters.Characters;
            var parts = new List<string>();
            for (int i = 0; i < chars.Count; i++)
                parts.Add(((ComboBitmask & (1 << i)) != 0) ? "V" : "H");
            return string.Join("/", parts);
        }

        public ERoom GetAssignedRoom(CharacterDef def)
        {
            string roomName = SplitRoomLayout
                ? (def.Placement?.SplitRoom ?? "BigRoom")
                : (def.Placement?.TogetherRoom ?? "BigRoom");

            return Enum.TryParse<ERoom>(roomName, true, out var parsed) ? parsed : ERoom.BigRoom;
        }

        public void ProcessOvernightRule(ScenarioPackBundle pack)
        {
            if (!DoorEncounterCompleted || OvernightSlaughterOccurred) return;
            int minVisitors = pack.Manifest.Rules?.OvernightSlaughterMinVisitors ?? 2;

            int aliveVisitors = Characters.Values.Count(c => c.IsAdmitted && c.IsAlive && c.IsVisitor);
            if (aliveVisitors < minVisitors) return;

            var victim = Characters.Values.FirstOrDefault(c => c.IsAdmitted && c.IsAlive && !c.IsVisitor);
            if (victim != null)
            {
                victim.IsAlive = false;
                victim.WasKilledOvernight = true;
                OvernightSlaughterOccurred = true;
                MelonLogger.Warning($"[ScenarioEngine] Overnight Visitor rule triggered ({aliveVisitors} Visitors): {victim.DisplayName} killed overnight.");
            }
        }
    }

    public class EngineSaveBlob
    {
        public HashSet<string> TriggeredPackIds { get; set; } = new();
        public Dictionary<string, PackRunState> ActivePackStates { get; set; } = new();
    }

    public static class EngineSaveStore
    {
        private static string SavePath =>
            Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "NINAH_ScenarioEngine_Save.json");

        public static void Save(EngineSaveBlob blob)
        {
            try
            {
                Directory.CreateDirectory(MelonLoader.Utils.MelonEnvironment.UserDataDirectory);
                File.WriteAllText(SavePath, JsonSerializer.Serialize(blob, ScenarioPackBundle.JsonOpts));
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] Save failed: {ex.Message}");
            }
        }

        public static EngineSaveBlob Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return new EngineSaveBlob();
                return JsonSerializer.Deserialize<EngineSaveBlob>(File.ReadAllText(SavePath), ScenarioPackBundle.JsonOpts)
                       ?? new EngineSaveBlob();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] Save load failed: {ex.Message}");
                return new EngineSaveBlob();
            }
        }
    }
}
