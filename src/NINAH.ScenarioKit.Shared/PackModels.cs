using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NINAH.ScenarioKit.Shared
{
    public class ScenarioPackBundle
    {
        [JsonIgnore] public string FolderPath { get; set; }
        public PackManifest Manifest { get; set; } = new();
        public CharactersFile Characters { get; set; } = new();
        public PathwaysFile Pathways { get; set; } = new();

        public static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static ScenarioPackBundle LoadFromDirectory(string packDir)
        {
            var bundle = new ScenarioPackBundle { FolderPath = packDir };
            string packPath = Path.Combine(packDir, "pack.json");
            string charsPath = Path.Combine(packDir, "characters.json");
            string pathsPath = Path.Combine(packDir, "pathways.json");

            if (File.Exists(packPath))
                bundle.Manifest = JsonSerializer.Deserialize<PackManifest>(File.ReadAllText(packPath), JsonOpts) ?? new PackManifest();
            if (File.Exists(charsPath))
                bundle.Characters = JsonSerializer.Deserialize<CharactersFile>(File.ReadAllText(charsPath), JsonOpts) ?? new CharactersFile();
            if (File.Exists(pathsPath))
                bundle.Pathways = JsonSerializer.Deserialize<PathwaysFile>(File.ReadAllText(pathsPath), JsonOpts) ?? new PathwaysFile();

            return bundle;
        }

        public void SaveToDirectory(string packDir)
        {
            Directory.CreateDirectory(packDir);
            Directory.CreateDirectory(Path.Combine(packDir, "art"));
            Directory.CreateDirectory(Path.Combine(packDir, "art", "signs"));
            Directory.CreateDirectory(Path.Combine(packDir, "audio"));

            File.WriteAllText(Path.Combine(packDir, "pack.json"), JsonSerializer.Serialize(Manifest, JsonOpts));
            File.WriteAllText(Path.Combine(packDir, "characters.json"), JsonSerializer.Serialize(Characters, JsonOpts));
            File.WriteAllText(Path.Combine(packDir, "pathways.json"), JsonSerializer.Serialize(Pathways, JsonOpts));
            FolderPath = packDir;
        }
    }

    public class PackManifest
    {
        public string SchemaVersion { get; set; } = "1.0";
        public string Id { get; set; } = "new_scenario";
        public string Name { get; set; } = "New Scenario";
        public string Author { get; set; } = "mrt";
        public string Version { get; set; } = "1.0.0";
        public string Description { get; set; } = "";
        public string DefaultLanguage { get; set; } = "en";
        public List<string> SupportedLanguages { get; set; } = new() { "en" };
        public Dictionary<string, string> LanguageNames { get; set; } = new();

        public TriggerConfig Trigger { get; set; } = new();
        public PackRules Rules { get; set; } = new();
        public DoorStageConfig DoorStage { get; set; } = new();
        public NightDoorAudioConfig NightDoorAudio { get; set; } = new();
    }

    public class TriggerConfig
    {
        // "first_guest_night" | "any_night_first_guest" | "manual_f9"
        public string Mode { get; set; } = "first_guest_night";
        public int Night { get; set; } = 1;
        public int Priority { get; set; } = 100;
        public bool SkipTutorialCharacters { get; set; } = true;
    }

    public class PackRules
    {
        public bool AllowSplitAdmit { get; set; } = false;
        public int OvernightSlaughterMinVisitors { get; set; } = 2;
        public int InspectionEnergyCost { get; set; } = 1;
        public bool UseRealShotgunVisual { get; set; } = true;
        public bool UseRealVisualSigns { get; set; } = true;
        public bool SingleDoorSpriteMode { get; set; } = true;
    }

    public class DoorStageConfig
    {
        public string SpritePath { get; set; } = "art/door_main.png";
        public float Scale { get; set; } = 1.45f;
        public float OffsetX { get; set; } = 0f;
        public float OffsetY { get; set; } = -170f;
    }

    public class NightDoorAudioConfig
    {
        public bool Enabled { get; set; } = true;
        public string ClipPath { get; set; } = "audio/door_muffled.wav";
        public float Volume { get; set; } = 0.42f;
        public bool PlayInsideRoomsAtNight { get; set; } = true;
        public bool PlayAtFrontDoorBeforeAdmit { get; set; } = false;
        public int MinAliveGuestsInRoom { get; set; } = 1;
        public string Preset { get; set; } = "thick_wooden_door";
        public float LowpassHz { get; set; } = 330f;
        public float EchoMix { get; set; } = 0.24f;
    }

    public class CharactersFile
    {
        public List<CharacterDef> Characters { get; set; } = new();
        public List<ComboDef> Combinations { get; set; } = new();
    }

    public class CharacterDef
    {
        public string Id { get; set; } = "guest_1";
        public string DisplayName { get; set; } = "Stranger";
        public string GenderPool { get; set; } = "male"; // "male" | "female" | "any"
        public string Bio { get; set; } = "";
        public CharacterArtConfig Art { get; set; } = new();
        public RoomPlacementConfig Placement { get; set; } = new();
        public CharacterSignsConfig Signs { get; set; } = new();
        public string RoomGraphId { get; set; } = "";
        public Dictionary<string, Dictionary<string, string>> InspectionReactions { get; set; } = new();
    }

    public class CharacterArtConfig
    {
        public string SitSprite { get; set; } = "";
        public string TalkPortrait { get; set; } = "";
        public string CorpseSprite { get; set; } = "";
    }

    public class RoomPlacementConfig
    {
        public string TogetherRoom { get; set; } = "BigRoom"; // BigRoom, Office, Kitchen, Bathroom, Pantry, Bedroom
        public string SplitRoom { get; set; } = "BigRoom";
        public int ZOrder { get; set; } = 1;
        public NormalizedRect AliveAnchor { get; set; } = new(0.56f, 0.14f, 0.84f, 0.62f);
        public NormalizedRect DeadAnchor { get; set; } = new(0.58f, 0.12f, 0.82f, 0.44f);
    }

    public class NormalizedRect
    {
        public float MinX { get; set; }
        public float MinY { get; set; }
        public float MaxX { get; set; }
        public float MaxY { get; set; }

        public NormalizedRect() { }
        public NormalizedRect(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
        }
    }

    public class CharacterSignsConfig
    {
        // Source tokens: "vanilla_male", "vanilla_female", "vanilla:<ECharacterType>", "custom:<relPath>"
        public SignPairConfig Eye { get; set; } = new("vanilla_male", "vanilla_male");
        public SignPairConfig Teeth { get; set; } = new("vanilla_male", "vanilla_male");
        public SignPairConfig Hands { get; set; } = new("vanilla_male", "vanilla_male");
        public SignPairConfig Armpit { get; set; } = new("vanilla_male", "vanilla_male");
        public SignPairConfig Ear { get; set; } = new("vanilla_male", "vanilla_male");
        public SignPairConfig AuraPhoto { get; set; } = new("vanilla_male", "vanilla_male");
    }

    public class SignPairConfig
    {
        public string HumanSource { get; set; } = "vanilla_male";
        public string VisitorSource { get; set; } = "vanilla_male";

        public SignPairConfig() { }
        public SignPairConfig(string human, string visitor)
        {
            HumanSource = human;
            VisitorSource = visitor;
        }
    }

    public class ComboDef
    {
        public int Bitmask { get; set; }
        public string Code { get; set; } = "H";
        public string Name { get; set; } = "All Human";
        public int Weight { get; set; } = 1;
        public string Notes { get; set; } = "";
    }

    public class PathwaysFile
    {
        public Dictionary<string, PathwayGraph> Graphs { get; set; } = new();
    }

    public class PathwayGraph
    {
        public string Id { get; set; } = "door";
        public string Title { get; set; } = "Front Door Encounter";
        public string Context { get; set; } = "door"; // "door" | "room"
        public string CharacterId { get; set; } = "";
        public string EntryNodeId { get; set; } = "start";
        public List<PathwayNode> Nodes { get; set; } = new();

        public PathwayNode FindNode(string id)
        {
            if (string.IsNullOrEmpty(id) || Nodes == null) return null;
            foreach (var n in Nodes)
                if (n != null && n.Id == id) return n;
            return null;
        }
    }

    public class PathwayNode
    {
        public string Id { get; set; } = "";
        // "dialogue" | "choice" | "condition" | "inspect_menu" | "inspect_sign" | "shotgun" | "admit" | "end"
        public string Type { get; set; } = "dialogue";
        public float X { get; set; }
        public float Y { get; set; }
        public string Title { get; set; } = "";
        public string SpeakerId { get; set; } = "";
        public string SpeakerName { get; set; } = "";
        public Dictionary<string, string> Text { get; set; } = new();

        public string Condition { get; set; } = "";
        public string NextId { get; set; } = "";
        public string TrueNextId { get; set; } = "";
        public string FalseNextId { get; set; } = "";

        public string InspectSign { get; set; } = "";
        public string TargetCharacterId { get; set; } = "";
        public List<string> AdmitCharacterIds { get; set; } = new(); // for "admit" node; empty = refuse all, ["*"] = admit all

        public List<NodeEffect> Effects { get; set; } = new();
        public List<ChoiceOption> Options { get; set; } = new();
    }

    public class NodeEffect
    {
        // "addTension" | "setTension" | "setFlag" | "clearFlag" | "markAsked" | "playSound" | "admitAll" | "refuseAll"
        public string Type { get; set; } = "";
        public string Value { get; set; } = "";
    }

    public class ChoiceOption
    {
        public string Id { get; set; } = "";
        public Dictionary<string, string> Label { get; set; } = new();
        public string NextId { get; set; } = "";
        public string Condition { get; set; } = "";
        public string HideIfAsked { get; set; } = "";
        public int EnergyCost { get; set; } = 0;
    }

    public static class LocalizationHelper
    {
        public static string Resolve(Dictionary<string, string> dict, string lang, string fallback = "en")
        {
            if (dict == null || dict.Count == 0) return "";

            string TryFind(string code)
            {
                if (string.IsNullOrWhiteSpace(code)) return null;
                if (dict.TryGetValue(code, out var exact) && !string.IsNullOrWhiteSpace(exact))
                    return exact;
                foreach (var kv in dict)
                    if (kv.Key.Equals(code, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
                        return kv.Value;

                // Regional fallback: e.g. "pt-br" -> "pt", "es-ar" -> "es"
                int dash = code.IndexOf('-');
                if (dash > 0)
                {
                    string baseCode = code.Substring(0, dash);
                    foreach (var kv in dict)
                        if (kv.Key.Equals(baseCode, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
                            return kv.Value;
                }
                return null;
            }

            return TryFind(lang) ?? TryFind(fallback) ?? FirstNonEmpty(dict);
        }

        private static string FirstNonEmpty(Dictionary<string, string> dict)
        {
            foreach (var kv in dict)
                if (!string.IsNullOrWhiteSpace(kv.Value)) return kv.Value;
            return "";
        }

        public static string MatchSupportedLanguage(string gameLocaleCode, PackManifest manifest)
        {
            string def = string.IsNullOrWhiteSpace(manifest?.DefaultLanguage) ? "en" : manifest.DefaultLanguage;
            var supported = manifest?.SupportedLanguages;
            if (string.IsNullOrWhiteSpace(gameLocaleCode) || supported == null || supported.Count == 0)
                return def;

            foreach (var s in supported)
                if (s.Equals(gameLocaleCode, StringComparison.OrdinalIgnoreCase))
                    return s;

            string baseGame = gameLocaleCode.Contains('-') ? gameLocaleCode.Split('-')[0] : gameLocaleCode;
            foreach (var s in supported)
            {
                string baseSup = s.Contains('-') ? s.Split('-')[0] : s;
                if (baseSup.Equals(baseGame, StringComparison.OrdinalIgnoreCase))
                    return s;
            }

            return def;
        }
    }
}
