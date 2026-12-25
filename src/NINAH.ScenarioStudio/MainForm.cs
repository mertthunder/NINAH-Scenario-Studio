using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NINAH.ScenarioKit.Shared;

namespace NINAH.ScenarioStudio
{
    public class MainForm : Form
    {
        private readonly WebView2 _webView;
        private readonly string _initialPackArg;
        private string _activePackDir;
        private string _detectedGameDir;
        private string _kitRootDir;

        private static readonly JsonSerializerOptions JsonOpts = ScenarioPackBundle.JsonOpts;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public MainForm(string initialPackArg)
        {
            _initialPackArg = initialPackArg;
            Text = "NINAH Scenario Studio — by mrt";
            Width = 1480;
            Height = 920;
            MinimumSize = new Size(1120, 720);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(7, 13, 13);

            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
            catch { }

            LocateDirectories();

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(7, 13, 13)
            };
            Controls.Add(_webView);
            Load += async (_, _) => await InitWebViewAsync();
        }

        private void LocateDirectories()
        {
            string exeDir = AppContext.BaseDirectory;
            DirectoryInfo cur = new DirectoryInfo(exeDir);
            for (int i = 0; i < 6 && cur != null; i++)
            {
                if (Directory.Exists(Path.Combine(cur.FullName, "examples")) &&
                    Directory.Exists(Path.Combine(cur.FullName, "src")))
                {
                    _kitRootDir = cur.FullName;
                    break;
                }
                cur = cur.Parent;
            }
            _kitRootDir ??= exeDir;

            // Detect No, I'm not a Human directory automatically (parent of kit or exe)
            cur = new DirectoryInfo(_kitRootDir);
            for (int i = 0; i < 4 && cur != null; i++)
            {
                if (File.Exists(Path.Combine(cur.FullName, "NoImNotAHuman.exe")))
                {
                    _detectedGameDir = cur.FullName;
                    break;
                }
                cur = cur.Parent;
            }

            if (!string.IsNullOrWhiteSpace(_initialPackArg) && Directory.Exists(_initialPackArg))
            {
                _activePackDir = _initialPackArg;
            }
            else
            {
                string michaelExample = Path.Combine(_kitRootDir, "examples", "michael_scott_example");
                if (Directory.Exists(michaelExample))
                    _activePackDir = michaelExample;
            }
        }

        private async Task InitWebViewAsync()
        {
            try
            {
                string userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NINAHScenarioStudio", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await _webView.EnsureCoreWebView2Async(env);

                _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
                _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;

                string wwwDir = Path.Combine(AppContext.BaseDirectory, "www");
                if (!Directory.Exists(wwwDir))
                    wwwDir = Path.Combine(_kitRootDir, "src", "NINAH.ScenarioStudio", "www");

                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "studio.local", wwwDir, CoreWebView2HostResourceAccessKind.Allow);

                EnsureStagesCachedAndMapped(false);
                RemapPackHost();

                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _webView.CoreWebView2.Navigate("https://studio.local/index.html");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to initialize WebView2 Studio UI:\n{ex.Message}", "NINAH Scenario Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RemapPackHost()
        {
            if (_webView?.CoreWebView2 == null) return;
            if (!string.IsNullOrEmpty(_activePackDir) && Directory.Exists(_activePackDir))
            {
                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "pack.local", _activePackDir, CoreWebView2HostResourceAccessKind.Allow);
            }
        }

        private StageExtractResult EnsureStagesCachedAndMapped(bool forceReextract)
        {
            string cacheDir = GameStageExtractor.DefaultCacheDir;
            Directory.CreateDirectory(cacheDir);

            StageExtractResult res = null;
            var cached = GameStageExtractor.GetCachedStages(cacheDir);
            if ((forceReextract || cached.Count < 8) && !string.IsNullOrEmpty(_detectedGameDir))
            {
                res = GameStageExtractor.ExtractFromGameDirectory(_detectedGameDir, cacheDir);
            }
            else
            {
                res = new StageExtractResult
                {
                    Success = cached.Count > 0,
                    CacheDir = cacheDir,
                    ExtractedStages = cached,
                    Message = cached.Count > 0
                        ? $"Loaded {cached.Count} cached real in-game stage backgrounds."
                        : "Set your 'No, I'm not a Human' game folder to extract real in-game stage backgrounds."
                };
            }

            if (_webView?.CoreWebView2 != null)
            {
                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "stages.local", cacheDir, CoreWebView2HostResourceAccessKind.Allow);
            }
            return res;
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string id = "";
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var root = doc.RootElement;
                id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : "";
                string cmd = root.GetProperty("cmd").GetString();
                JsonElement payload = root.TryGetProperty("payload", out var pEl) ? pEl : default;

                object result = cmd switch
                {
                    "getInitialState" => HandleGetInitialState(),
                    "openPackFolder" => HandleOpenPackFolder(),
                    "loadPackPath" => HandleLoadPackPath(payload),
                    "newPack" => HandleNewPack(payload),
                    "savePack" => HandleSavePack(payload),
                    "validatePack" => HandleValidatePack(payload),
                    "pickImageAsset" => HandlePickImageAsset(payload),
                    "pickAudioSource" => HandlePickAudioSource(),
                    "readPackAudioBase64" => HandleReadPackAudioBase64(payload),
                    "saveBakedWav" => HandleSaveBakedWav(payload),
                    "exportZip" => HandleExportZip(),
                    "installToGame" => HandleInstallToGame(payload),
                    "openInExplorer" => HandleOpenInExplorer(),
                    "extractGameStages" => HandleExtractGameStages(payload),
                    "selectGameFolder" => HandleSelectGameFolder(),
                    _ => new { error = $"Unknown command: {cmd}" }
                };

                Reply(id, true, result);
            }
            catch (Exception ex)
            {
                Reply(id, false, new { error = ex.Message });
            }
        }

        private void Reply(string id, bool ok, object data)
        {
            var json = JsonSerializer.Serialize(new { id, ok, data }, JsonOpts);
            _webView.CoreWebView2.PostWebMessageAsJson(json);
        }

        private object HandleGetInitialState()
        {
            RemapPackHost();
            ScenarioPackBundle pack = null;
            List<ValidationIssue> issues = new();
            if (!string.IsNullOrEmpty(_activePackDir) && Directory.Exists(_activePackDir))
            {
                pack = ScenarioPackBundle.LoadFromDirectory(_activePackDir);
                issues = PackValidator.Validate(pack);
            }

            var knownPacks = new List<object>();
            void ScanDir(string dir, string group)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    if (!File.Exists(Path.Combine(sub, "pack.json"))) continue;
                    try
                    {
                        var b = ScenarioPackBundle.LoadFromDirectory(sub);
                        knownPacks.Add(new { name = b.Manifest.Name, id = b.Manifest.Id, path = sub, group });
                    }
                    catch { }
                }
            }

            ScanDir(Path.Combine(_kitRootDir, "examples"), "Examples");
            if (!string.IsNullOrEmpty(_detectedGameDir))
                ScanDir(Path.Combine(_detectedGameDir, "Mods", "ScenarioPacks"), "Game Mods");

            return new
            {
                packDir = _activePackDir ?? "",
                gameDir = _detectedGameDir ?? "",
                kitRoot = _kitRootDir ?? "",
                pack,
                issues,
                knownPacks,
                stagesAvailable = GameStageExtractor.GetCachedStages(),
                cacheBust = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }

        private object HandleOpenPackFolder()
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Select a Scenario Pack folder (containing pack.json)",
                UseDescriptionForTitle = true,
                SelectedPath = !string.IsNullOrEmpty(_activePackDir) ? Path.GetDirectoryName(_activePackDir) : _kitRootDir
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            _activePackDir = dlg.SelectedPath;
            return HandleGetInitialState();
        }

        private object HandleLoadPackPath(JsonElement payload)
        {
            string path = payload.GetProperty("path").GetString();
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                throw new Exception("Pack folder does not exist.");
            _activePackDir = path;
            return HandleGetInitialState();
        }

        private object HandleNewPack(JsonElement payload)
        {
            string id = payload.TryGetProperty("id", out var idEl) ? idEl.GetString() : "my_new_scenario";
            string name = payload.TryGetProperty("name", out var nEl) ? nEl.GetString() : "My New Scenario";
            string author = payload.TryGetProperty("author", out var aEl) ? aEl.GetString() : "mrt";
            string defaultLang = payload.TryGetProperty("defaultLanguage", out var lEl) ? lEl.GetString() : "en";
            if (string.IsNullOrWhiteSpace(defaultLang)) defaultLang = "en";
            defaultLang = defaultLang.Trim().ToLowerInvariant();
            string langDisplay = payload.TryGetProperty("languageName", out var lnEl) ? lnEl.GetString() : defaultLang.ToUpperInvariant();

            id = new string(id.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
            if (string.IsNullOrWhiteSpace(id)) id = "custom_pack";

            using var dlg = new FolderBrowserDialog
            {
                Description = $"Choose parent folder where '{id}' will be created",
                UseDescriptionForTitle = true,
                SelectedPath = Path.Combine(_kitRootDir, "examples")
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            string packDir = Path.Combine(dlg.SelectedPath, id);
            var bundle = CreateBlankStarterPack(id, name, author, defaultLang, langDisplay);
            bundle.SaveToDirectory(packDir);
            _activePackDir = packDir;
            return HandleGetInitialState();
        }

        private object HandleSavePack(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_activePackDir))
                throw new Exception("No active pack directory.");

            var bundle = JsonSerializer.Deserialize<ScenarioPackBundle>(payload.GetRawText(), JsonOpts);
            if (bundle == null) throw new Exception("Invalid pack payload.");
            bundle.SaveToDirectory(_activePackDir);
            RemapPackHost();
            var issues = PackValidator.Validate(bundle);
            return new { saved = true, packDir = _activePackDir, issues, cacheBust = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        }

        private object HandleValidatePack(JsonElement payload)
        {
            var bundle = JsonSerializer.Deserialize<ScenarioPackBundle>(payload.GetRawText(), JsonOpts);
            bundle.FolderPath = _activePackDir;
            return new { issues = PackValidator.Validate(bundle) };
        }

        private object HandlePickImageAsset(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_activePackDir))
                throw new Exception("Open or create a pack first.");

            string targetSubfolder = payload.TryGetProperty("subfolder", out var sEl) ? sEl.GetString() : "art";
            string suggestedName = payload.TryGetProperty("targetName", out var tEl) ? tEl.GetString() : "";

            using var dlg = new OpenFileDialog
            {
                Title = "Select PNG/JPG Sprite Image",
                Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            string destDir = Path.Combine(_activePackDir, targetSubfolder.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(destDir);
            string ext = Path.GetExtension(dlg.FileName);
            string fileName = string.IsNullOrWhiteSpace(suggestedName)
                ? Path.GetFileName(dlg.FileName)
                : (Path.HasExtension(suggestedName) ? suggestedName : suggestedName + ext);

            string destPath = Path.Combine(destDir, fileName);
            File.Copy(dlg.FileName, destPath, true);
            string relPath = Path.GetRelativePath(_activePackDir, destPath).Replace('\\', '/');
            return new { cancelled = false, relativePath = relPath, cacheBust = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        }

        private object HandlePickAudioSource()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Select Audio Clip to Muffle (MP3 / WAV / OGG)",
                Filter = "Audio Files (*.mp3;*.wav;*.ogg;*.m4a)|*.mp3;*.wav;*.ogg;*.m4a|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            byte[] bytes = File.ReadAllBytes(dlg.FileName);
            return new
            {
                cancelled = false,
                fileName = Path.GetFileName(dlg.FileName),
                base64 = Convert.ToBase64String(bytes)
            };
        }

        private object HandleReadPackAudioBase64(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_activePackDir)) return new { exists = false };
            string rel = payload.TryGetProperty("relativePath", out var rEl) ? rEl.GetString() : "audio/door_muffled.wav";
            if (string.IsNullOrWhiteSpace(rel)) return new { exists = false };
            string full = Path.Combine(_activePackDir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return new { exists = false };
            return new
            {
                exists = true,
                fileName = Path.GetFileName(full),
                sizeBytes = new FileInfo(full).Length,
                base64 = Convert.ToBase64String(File.ReadAllBytes(full))
            };
        }

        private object HandleSaveBakedWav(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_activePackDir))
                throw new Exception("Open or create a pack first.");

            string rel = payload.TryGetProperty("relativePath", out var rEl) ? rEl.GetString() : "audio/door_muffled.wav";
            string b64 = payload.GetProperty("base64").GetString();
            byte[] bytes = Convert.FromBase64String(b64);

            string full = Path.Combine(_activePackDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, bytes);
            return new { saved = true, relativePath = rel, sizeBytes = bytes.Length };
        }

        private object HandleExportZip()
        {
            if (string.IsNullOrEmpty(_activePackDir) || !Directory.Exists(_activePackDir))
                throw new Exception("No active pack to export.");

            var pack = ScenarioPackBundle.LoadFromDirectory(_activePackDir);
            using var dlg = new SaveFileDialog
            {
                Title = "Export Shareable Scenario Pack",
                FileName = $"{pack.Manifest.Id}_v{pack.Manifest.Version}.ninahpack",
                Filter = "NINAH Scenario Pack (*.ninahpack)|*.ninahpack|ZIP Archive (*.zip)|*.zip"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
            ZipFile.CreateFromDirectory(_activePackDir, dlg.FileName, CompressionLevel.Optimal, true);
            return new { cancelled = false, path = dlg.FileName };
        }

        private object HandleInstallToGame(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_activePackDir))
                throw new Exception("No active pack loaded.");

            bool alsoInstallEngine = payload.TryGetProperty("installEngineDll", out var eEl) && eEl.GetBoolean();
            string gameDir = _detectedGameDir;
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
            {
                using var dlg = new FolderBrowserDialog { Description = "Locate your 'No, I'm not a Human' game directory" };
                if (dlg.ShowDialog(this) != DialogResult.OK) return new { cancelled = true };
                gameDir = dlg.SelectedPath;
                _detectedGameDir = gameDir;
            }

            var pack = ScenarioPackBundle.LoadFromDirectory(_activePackDir);
            string destPackDir = Path.Combine(gameDir, "Mods", "ScenarioPacks", pack.Manifest.Id);
            CopyDirectory(_activePackDir, destPackDir);

            string engineNote = "";
            if (alsoInstallEngine)
            {
                string srcDll = Path.Combine(_kitRootDir, "dist", "NINAH.ScenarioEngine.dll");
                if (File.Exists(srcDll))
                {
                    string modsDir = Path.Combine(gameDir, "Mods");
                    Directory.CreateDirectory(modsDir);
                    File.Copy(srcDll, Path.Combine(modsDir, "NINAH.ScenarioEngine.dll"), true);
                    engineNote = File.Exists(Path.Combine(modsDir, "GibiScenarioMod.dll"))
                        ? "Installed NINAH.ScenarioEngine.dll. Note: GibiScenarioMod.dll is also in Mods/ — move one out if both target Night 1."
                        : "Installed NINAH.ScenarioEngine.dll into Mods/.";
                }
                else
                {
                    engineNote = "Pack installed! (Build NINAH.ScenarioEngine first to copy the DLL.)";
                }
            }

            return new { cancelled = false, destPackDir, engineNote };
        }

        private object HandleOpenInExplorer()
        {
            if (!string.IsNullOrEmpty(_activePackDir) && Directory.Exists(_activePackDir))
                Process.Start(new ProcessStartInfo { FileName = _activePackDir, UseShellExecute = true });
            return new { opened = true };
        }

        private object HandleSelectGameFolder()
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Select your 'No, I'm not a Human' game directory (containing NoImNotAHuman_Data)",
                UseDescriptionForTitle = true,
                SelectedPath = !string.IsNullOrEmpty(_detectedGameDir) ? _detectedGameDir : _kitRootDir
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return new { cancelled = true };

            _detectedGameDir = dlg.SelectedPath;
            var res = EnsureStagesCachedAndMapped(true);
            return new
            {
                cancelled = false,
                gameDir = _detectedGameDir,
                success = res.Success,
                message = res.Message,
                stagesAvailable = GameStageExtractor.GetCachedStages(),
                cacheBust = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }

        private object HandleExtractGameStages(JsonElement payload)
        {
            if (string.IsNullOrEmpty(_detectedGameDir) || !Directory.Exists(_detectedGameDir))
                return HandleSelectGameFolder();

            var res = EnsureStagesCachedAndMapped(true);
            return new
            {
                cancelled = false,
                gameDir = _detectedGameDir,
                success = res.Success,
                message = res.Message,
                stagesAvailable = GameStageExtractor.GetCachedStages(),
                cacheBust = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (var file in Directory.GetFiles(sourceDir))
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(sourceDir))
                CopyDirectory(dir, Path.Combine(destDir, Path.GetFileName(dir)));
        }

        private static ScenarioPackBundle CreateBlankStarterPack(string id, string name, string author, string defaultLang, string langDisplay)
        {
            var pack = new ScenarioPackBundle();
            pack.Manifest.Id = id;
            pack.Manifest.Name = name;
            pack.Manifest.Author = author;
            pack.Manifest.DefaultLanguage = defaultLang;
            pack.Manifest.SupportedLanguages = new List<string> { defaultLang };
            pack.Manifest.LanguageNames = new Dictionary<string, string> { [defaultLang] = langDisplay };
            pack.Manifest.Description = "Custom scenario created with NINAH Scenario Studio.";

            pack.Characters.Characters.Add(new CharacterDef
            {
                Id = "guest1",
                DisplayName = "Stranger",
                GenderPool = "male",
                RoomGraphId = "room_guest1",
                Art = new CharacterArtConfig { SitSprite = "art/sit_guest1.png", TalkPortrait = "art/talk_guest1.png" }
            });
            pack.Characters.Combinations.Add(new ComboDef { Bitmask = 0, Code = "H", Name = "Human", Weight = 1 });
            pack.Characters.Combinations.Add(new ComboDef { Bitmask = 1, Code = "V", Name = "Visitor", Weight = 1 });

            pack.Pathways.Graphs["door"] = new PathwayGraph
            {
                Id = "door",
                Title = "Front Door Encounter",
                Context = "door",
                EntryNodeId = "intro",
                Nodes = new List<PathwayNode>
                {
                    new() { Id = "intro", Type = "dialogue", X = 80, Y = 160, Title = "Intro", SpeakerId = "guest1", NextId = "hub",
                        Text = new() { [defaultLang] = "Evening neighbor. Can I stay until morning?" } },
                    new() { Id = "hub", Type = "choice", X = 380, Y = 160, Title = "Door Choices", Options = new()
                    {
                        new() { Id = "o1", Label = new() { [defaultLang] = "Let them inside" }, NextId = "admit_yes" },
                        new() { Id = "o2", Label = new() { [defaultLang] = "Turn them away" }, NextId = "admit_no" }
                    }},
                    new() { Id = "admit_yes", Type = "admit", X = 700, Y = 90, Title = "Admit Guest", AdmitCharacterIds = new() { "*" }, NextId = "end_door" },
                    new() { Id = "admit_no", Type = "admit", X = 700, Y = 240, Title = "Refuse Guest", AdmitCharacterIds = new(), NextId = "end_door" },
                    new() { Id = "end_door", Type = "end", X = 980, Y = 160, Title = "End Door" }
                }
            };

            pack.Pathways.Graphs["room_guest1"] = new PathwayGraph
            {
                Id = "room_guest1",
                Title = "Room — Stranger",
                Context = "room",
                CharacterId = "guest1",
                EntryNodeId = "greet",
                Nodes = new List<PathwayNode>
                {
                    new() { Id = "greet", Type = "dialogue", X = 80, Y = 160, Title = "Greeting", SpeakerId = "guest1", NextId = "menu",
                        Text = new() { [defaultLang] = "Thanks for letting me sit here." } },
                    new() { Id = "menu", Type = "choice", X = 380, Y = 160, Title = "Room Menu", Options = new()
                    {
                        new() { Id = "r1", Label = new() { [defaultLang] = "Inspect..." }, NextId = "inspect" },
                        new() { Id = "r2", Label = new() { [defaultLang] = "Raise Shotgun" }, NextId = "gun" },
                        new() { Id = "r3", Label = new() { [defaultLang] = "Leave" }, NextId = "done" }
                    }},
                    new() { Id = "inspect", Type = "inspect_menu", X = 700, Y = 60, Title = "Visual Sign Checks", TargetCharacterId = "guest1", NextId = "menu" },
                    new() { Id = "gun", Type = "shotgun", X = 700, Y = 180, Title = "Shotgun Execution", TargetCharacterId = "guest1", FalseNextId = "menu" },
                    new() { Id = "done", Type = "end", X = 700, Y = 300, Title = "Leave" }
                }
            };

            return pack;
        }
    }
}
