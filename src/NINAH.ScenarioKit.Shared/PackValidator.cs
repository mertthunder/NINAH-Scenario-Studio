using System;
using System.Collections.Generic;
using System.IO;

namespace NINAH.ScenarioKit.Shared
{
    public class ValidationIssue
    {
        public string Severity { get; set; } // "error" | "warning"
        public string Scope { get; set; }
        public string Message { get; set; }

        public ValidationIssue(string severity, string scope, string message)
        {
            Severity = severity;
            Scope = scope;
            Message = message;
        }
    }

    public static class PackValidator
    {
        private static readonly HashSet<string> ValidRooms = new(StringComparer.OrdinalIgnoreCase)
        {
            "BigRoom", "Office", "Kitchen", "Bathroom", "Pantry", "Bedroom"
        };

        public static List<ValidationIssue> Validate(ScenarioPackBundle pack)
        {
            var issues = new List<ValidationIssue>();
            if (pack == null)
            {
                issues.Add(new ValidationIssue("error", "pack", "Pack bundle is null."));
                return issues;
            }

            var m = pack.Manifest;
            if (string.IsNullOrWhiteSpace(m.Id))
                issues.Add(new ValidationIssue("error", "pack.json", "Pack 'id' is required."));
            if (string.IsNullOrWhiteSpace(m.Name))
                issues.Add(new ValidationIssue("error", "pack.json", "Pack 'name' is required."));

            CheckAssetFile(pack.FolderPath, m.DoorStage?.SpritePath, "warning", "doorStage", "Front door sprite not found", issues);

            if (m.NightDoorAudio != null && m.NightDoorAudio.Enabled)
            {
                CheckAssetFile(pack.FolderPath, m.NightDoorAudio.ClipPath, "warning", "nightDoorAudio", "Muffled door audio WAV not found", issues);
                if (!string.IsNullOrEmpty(m.NightDoorAudio.ClipPath) &&
                    !m.NightDoorAudio.ClipPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ValidationIssue("error", "nightDoorAudio", "Runtime audio clip must be a 16-bit PCM .wav file (use Muffled Audio Lab to bake it)."));
                }
            }

            if (pack.Characters.Characters == null || pack.Characters.Characters.Count == 0)
            {
                issues.Add(new ValidationIssue("error", "characters.json", "At least 1 character is required."));
            }
            else
            {
                if (pack.Characters.Characters.Count > 4)
                    issues.Add(new ValidationIssue("warning", "characters.json", "More than 4 guests yields >16 combinations and may crowd a room."));

                var seenCharIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in pack.Characters.Characters)
                {
                    if (string.IsNullOrWhiteSpace(c.Id))
                        issues.Add(new ValidationIssue("error", "characters.json", "A character has an empty 'id'."));
                    else if (!seenCharIds.Add(c.Id))
                        issues.Add(new ValidationIssue("error", "characters.json", $"Duplicate character id '{c.Id}'."));

                    if (c.Placement != null)
                    {
                        if (!ValidRooms.Contains(c.Placement.TogetherRoom))
                            issues.Add(new ValidationIssue("error", $"character:{c.Id}", $"Invalid TogetherRoom '{c.Placement.TogetherRoom}'."));
                        if (!ValidRooms.Contains(c.Placement.SplitRoom))
                            issues.Add(new ValidationIssue("error", $"character:{c.Id}", $"Invalid SplitRoom '{c.Placement.SplitRoom}'."));
                    }

                    CheckAssetFile(pack.FolderPath, c.Art?.SitSprite, "warning", $"character:{c.Id}", "Sitting room sprite missing", issues);
                    CheckAssetFile(pack.FolderPath, c.Art?.TalkPortrait, "warning", $"character:{c.Id}", "Indoor talk portrait missing", issues);

                    if (!string.IsNullOrEmpty(c.RoomGraphId) && !pack.Pathways.Graphs.ContainsKey(c.RoomGraphId))
                        issues.Add(new ValidationIssue("error", $"character:{c.Id}", $"RoomGraphId '{c.RoomGraphId}' does not exist in pathways.json."));
                }
            }

            if (pack.Pathways.Graphs == null || !pack.Pathways.Graphs.ContainsKey("door"))
            {
                issues.Add(new ValidationIssue("error", "pathways.json", "Missing required 'door' pathway graph."));
            }
            else
            {
                foreach (var kv in pack.Pathways.Graphs)
                    ValidateGraph(kv.Key, kv.Value, issues);
            }

            return issues;
        }

        private static void ValidateGraph(string graphKey, PathwayGraph graph, List<ValidationIssue> issues)
        {
            if (graph == null || graph.Nodes == null || graph.Nodes.Count == 0)
            {
                issues.Add(new ValidationIssue("error", $"graph:{graphKey}", "Graph contains no nodes."));
                return;
            }

            var nodeIds = new HashSet<string>();
            foreach (var n in graph.Nodes)
            {
                if (string.IsNullOrWhiteSpace(n.Id))
                    issues.Add(new ValidationIssue("error", $"graph:{graphKey}", "A node has an empty id."));
                else if (!nodeIds.Add(n.Id))
                    issues.Add(new ValidationIssue("error", $"graph:{graphKey}", $"Duplicate node id '{n.Id}'."));
            }

            if (!nodeIds.Contains(graph.EntryNodeId))
                issues.Add(new ValidationIssue("error", $"graph:{graphKey}", $"EntryNodeId '{graph.EntryNodeId}' not found."));

            var reachable = new HashSet<string>();
            var stack = new Stack<string>();
            if (nodeIds.Contains(graph.EntryNodeId)) stack.Push(graph.EntryNodeId);

            while (stack.Count > 0)
            {
                string curId = stack.Pop();
                if (!reachable.Add(curId)) continue;
                var n = graph.FindNode(curId);
                if (n == null) continue;

                void Visit(string target, string label)
                {
                    if (string.IsNullOrEmpty(target)) return;
                    if (!nodeIds.Contains(target))
                        issues.Add(new ValidationIssue("error", $"graph:{graphKey}:{n.Id}", $"Broken {label} link -> '{target}'."));
                    else if (!reachable.Contains(target))
                        stack.Push(target);
                }

                Visit(n.NextId, "nextId");
                Visit(n.TrueNextId, "trueNextId");
                Visit(n.FalseNextId, "falseNextId");

                if (n.Options != null)
                {
                    if (n.Options.Count > 5)
                        issues.Add(new ValidationIssue("warning", $"graph:{graphKey}:{n.Id}", $"Choice node has {n.Options.Count} options (native DialogView looks best with <= 4)."));
                    foreach (var opt in n.Options)
                        Visit(opt.NextId, $"option '{opt.Id}'");
                }
            }

            foreach (var n in graph.Nodes)
            {
                if (!string.IsNullOrEmpty(n.Id) && !reachable.Contains(n.Id))
                    issues.Add(new ValidationIssue("warning", $"graph:{graphKey}:{n.Id}", $"Node '{n.Id}' is unreachable from entry '{graph.EntryNodeId}'."));
            }
        }

        private static void CheckAssetFile(string folder, string relPath, string severity, string scope, string label, List<ValidationIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(relPath)) return;
            string full = Path.Combine(folder, relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
                issues.Add(new ValidationIssue(severity, scope, $"{label}: {relPath}"));
        }
    }
}
