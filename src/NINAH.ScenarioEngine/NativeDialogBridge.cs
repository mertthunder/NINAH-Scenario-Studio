using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp_Code.Characters;
using Il2Cpp_Code.DialogSystem;
using Il2Cpp_Code.DialogSystem.Commands;
using Il2Cpp_Code.Infrastructure.DayNight;
using Il2Cpp_Code.Menues;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppYarn.Markup;
using Il2CppYarn.Unity;
using MelonLoader;
using NINAH.ScenarioKit.Shared;
using UnityEngine;

namespace NINAH.ScenarioEngine
{
    /// <summary>
    /// Generic JSON pathway graph interpreter driving No, I'm not a Human's NATIVE DialogView,
    /// DialogSignsView (real visual close-ups), DayNightController energy, and animated Gun.
    /// Zero hardcoded characters, zero custom UI overlays.
    /// </summary>
    public class NativeDialogBridge
    {
        private DialogView _dialogView;
        private LineView _lineView;
        private OptionsListView _optionsView;
        private ScenarioPackBundle _pack;
        private PackRunState _state;
        private PathwayGraph _graph;
        private AssetManager _assets;
        private SignDataFactory _signFactory;
        private DayNightController _dayNight;
        private Gun _gun;

        private bool _isActive;
        private bool _isRoomMode;
        private string _roomCharId;
        private bool _isShowingLine;
        private bool _isShowingSign;
        private bool _lineTypingComplete;
        private bool _isDismissing;
        private float _lastAdvanceTime;

        private LocalizedLine _currentLocLine;
        private PathwayNode _currentNode;
        private Action _afterLineOrSignAction;
        private Action _onFinished;
        private Sprite _appliedSprite;

        private Vector2 _savedAnchorPos;
        private Vector2 _savedSizeDelta;
        private Vector3 _savedLocalScale;
        private bool _hasSavedRect;
        private Il2CppSystem.Action _savedRequestInterrupt;

        private readonly Dictionary<string, bool> _splitSelection = new();

        public bool IsActive => _isActive;
        public bool NeedsAdvanceInput => _isActive && (_isShowingLine || _isShowingSign);

        public void StartGraph(
            DialogView dialogView,
            ScenarioPackBundle pack,
            PackRunState state,
            PathwayGraph graph,
            AssetManager assets,
            SignDataFactory signFactory,
            DayNightController dayNight,
            bool isRoomMode,
            string roomCharId,
            Action onFinished)
        {
            _dialogView = dialogView;
            _pack = pack;
            _state = state;
            _graph = graph;
            _assets = assets;
            _signFactory = signFactory;
            _dayNight = dayNight;
            _isRoomMode = isRoomMode;
            _roomCharId = roomCharId;
            _onFinished = onFinished;

            _isActive = true;
            _isShowingLine = false;
            _isShowingSign = false;
            _lineTypingComplete = false;
            _isDismissing = false;
            _splitSelection.Clear();
            foreach (var c in pack.Characters.Characters)
                _splitSelection[c.Id] = true;

            var runner = _dialogView._fakeDialogRunner;
            _lineView = runner.lineView;
            _optionsView = runner.optionsView;

            if (_lineView != null)
            {
                _savedRequestInterrupt = _lineView.requestInterrupt;
                _lineView.requestInterrupt = (Il2CppSystem.Action)(OnAdvanceRequested);
                _lineView.DialogueStarted();
            }
            if (_optionsView != null)
                _optionsView.DialogueStarted();

            ApplyPortrait();
            ExecuteNode(_graph.FindNode(_graph.EntryNodeId));
        }

        public void HandleAdvanceInput()
        {
            if (!_isActive || _isDismissing) return;
            if (Time.unscaledTime - _lastAdvanceTime < 0.14f) return;
            _lastAdvanceTime = Time.unscaledTime;

            if (_isShowingSign)
            {
                _isShowingSign = false;
                try { _dialogView?.StopShowingSign(); } catch { }
                var next = _afterLineOrSignAction;
                _afterLineOrSignAction = null;
                next?.Invoke();
                return;
            }

            if (_isShowingLine)
                OnAdvanceRequested();
        }

        private void OnAdvanceRequested()
        {
            if (!_isActive || !_isShowingLine || _isDismissing || _lineView == null) return;
            try
            {
                if (!_lineTypingComplete && _currentLocLine != null)
                {
                    _lineTypingComplete = true;
                    _lineView.InterruptLine(_currentLocLine, (Il2CppSystem.Action)(() => { _lineTypingComplete = true; }));
                    return;
                }

                _isDismissing = true;
                _isShowingLine = false;
                _lineView.DismissLine((Il2CppSystem.Action)(() =>
                {
                    _isDismissing = false;
                    var next = _afterLineOrSignAction;
                    _afterLineOrSignAction = null;
                    next?.Invoke();
                }));
            }
            catch
            {
                _isDismissing = false;
                _isShowingLine = false;
                var next = _afterLineOrSignAction;
                _afterLineOrSignAction = null;
                next?.Invoke();
            }
        }

        public void EnsurePortraitLocked()
        {
            if (!_isActive || _dialogView == null || _dialogView._character == null || _dialogView._character.Image == null)
                return;
            if (_appliedSprite != null && _dialogView._character.Image.sprite != _appliedSprite)
                ApplyPortrait();
        }

        private void ApplyPortrait()
        {
            try
            {
                var animImg = _dialogView._character;
                if (animImg == null || animImg.Image == null) return;
                animImg.StopAnimation();
                var img = animImg.Image;
                var rt = img.rectTransform;

                if (!_hasSavedRect)
                {
                    _savedAnchorPos = rt.anchoredPosition;
                    _savedSizeDelta = rt.sizeDelta;
                    _savedLocalScale = rt.localScale;
                    _hasSavedRect = true;
                }

                Sprite sp = null;
                if (_isRoomMode)
                {
                    var def = _pack.Characters.Characters.FirstOrDefault(c => c.Id == _roomCharId);
                    if (def != null)
                        sp = _assets.LoadSprite(_pack.FolderPath, def.Art?.TalkPortrait)
                             ?? _assets.LoadSprite(_pack.FolderPath, def.Art?.SitSprite);
                }
                sp ??= _assets.LoadSprite(_pack.FolderPath, _pack.Manifest.DoorStage?.SpritePath);

                if (sp != null)
                {
                    _appliedSprite = sp;
                    img.sprite = sp;
                    img.preserveAspect = true;
                    img.color = Color.white;
                    img.enabled = true;

                    if (_isRoomMode)
                    {
                        rt.localScale = new Vector3(1.20f, 1.20f, 1f);
                        rt.anchoredPosition = new Vector2(_savedAnchorPos.x, _savedAnchorPos.y - 60f);
                    }
                    else
                    {
                        var ds = _pack.Manifest.DoorStage ?? new DoorStageConfig();
                        rt.localScale = new Vector3(ds.Scale, ds.Scale, 1f);
                        rt.anchoredPosition = new Vector2(_savedAnchorPos.x + ds.OffsetX, _savedAnchorPos.y + ds.OffsetY);
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] ApplyPortrait note: {ex.Message}");
            }
        }

        private void ExecuteNode(PathwayNode node, int hopGuard = 0)
        {
            if (!_isActive || node == null || hopGuard > 32)
            {
                Finish();
                return;
            }

            _currentNode = node;
            ApplyEffects(node.Effects);

            switch ((node.Type ?? "dialogue").ToLowerInvariant())
            {
                case "condition":
                {
                    bool pass = ConditionEvaluator.Evaluate(node.Condition, _state);
                    string nextId = pass ? node.TrueNextId : node.FalseNextId;
                    ExecuteNode(_graph.FindNode(nextId), hopGuard + 1);
                    break;
                }

                case "dialogue":
                {
                    string speaker = ResolveSpeaker(node);
                    string body = LocalizationHelper.Resolve(node.Text, _state.Language, _pack.Manifest.DefaultLanguage);
                    var nextNode = _graph.FindNode(node.NextId);
                    bool autoShowChoice = nextNode != null && string.Equals(nextNode.Type, "choice", StringComparison.OrdinalIgnoreCase);

                    ShowLine(speaker, body, autoShowChoice, () => ExecuteNode(nextNode));
                    break;
                }

                case "choice":
                {
                    var items = new List<(string, Action)>();
                    if (node.Options != null)
                    {
                        foreach (var opt in node.Options)
                        {
                            if (!string.IsNullOrEmpty(opt.HideIfAsked) && _state.AskedTopics.Contains(opt.HideIfAsked))
                                continue;
                            if (!string.IsNullOrEmpty(opt.Condition) && !ConditionEvaluator.Evaluate(opt.Condition, _state))
                                continue;

                            string label = LocalizationHelper.Resolve(opt.Label, _state.Language, _pack.Manifest.DefaultLanguage);
                            var capturedNext = opt.NextId;
                            items.Add((label, () => ExecuteNode(_graph.FindNode(capturedNext))));
                        }
                    }
                    if (items.Count == 0) Finish();
                    else ShowNativeOptions(items);
                    break;
                }

                case "inspect_menu":
                {
                    string targetId = string.IsNullOrEmpty(node.TargetCharacterId) ? _roomCharId : node.TargetCharacterId;
                    ShowInspectMenu(targetId, node.NextId);
                    break;
                }

                case "inspect_sign":
                {
                    string targetId = string.IsNullOrEmpty(node.TargetCharacterId) ? _roomCharId : node.TargetCharacterId;
                    if (Enum.TryParse<ECharacterSign>(node.InspectSign, true, out var sign))
                        RunRealVisualInspection(targetId, sign, () => ExecuteNode(_graph.FindNode(node.NextId)));
                    else
                        ExecuteNode(_graph.FindNode(node.NextId), hopGuard + 1);
                    break;
                }

                case "shotgun":
                {
                    string targetId = string.IsNullOrEmpty(node.TargetCharacterId) ? _roomCharId : node.TargetCharacterId;
                    RunRealShotgunSequence(targetId, node.FalseNextId ?? node.NextId);
                    break;
                }

                case "admit":
                {
                    if (node.AdmitCharacterIds != null && node.AdmitCharacterIds.Contains("split"))
                    {
                        ShowSplitAdmitPicker(node.NextId);
                        return;
                    }

                    bool admitAll = node.AdmitCharacterIds != null && node.AdmitCharacterIds.Contains("*");
                    foreach (var c in _state.Characters.Values)
                    {
                        c.IsAdmitted = admitAll || (node.AdmitCharacterIds != null && node.AdmitCharacterIds.Contains(c.Id));
                    }
                    _state.DoorEncounterCompleted = true;
                    ExecuteNode(_graph.FindNode(node.NextId), hopGuard + 1);
                    break;
                }

                case "end":
                default:
                    Finish();
                    break;
            }
        }

        private void ShowInspectMenu(string charId, string returnNodeId)
        {
            bool tr = _state.Language.Equals("tr", StringComparison.OrdinalIgnoreCase);
            Action back = () => ExecuteNode(_graph.FindNode(returnNodeId));
            ShowNativeOptions(new List<(string, Action)>
            {
                (tr ? "Dişlerine bak" : "Check Teeth", () => RunRealVisualInspection(charId, ECharacterSign.Teeth, back)),
                (tr ? "Gözlerine bak" : "Check Eyes", () => RunRealVisualInspection(charId, ECharacterSign.Eye, back)),
                (tr ? "Ellerine bak" : "Check Hands", () => RunRealVisualInspection(charId, ECharacterSign.Hands, back)),
                (tr ? "Koltuk altı / Kulak / Aura..." : "Armpits / Ears / Aura...", () =>
                {
                    ShowNativeOptions(new List<(string, Action)>
                    {
                        (tr ? "Koltuk altlarına bak" : "Check Armpits", () => RunRealVisualInspection(charId, ECharacterSign.Armpit, back)),
                        (tr ? "Kulaklarına bak" : "Check Ears", () => RunRealVisualInspection(charId, ECharacterSign.Ear, back)),
                        (tr ? "Aura fotoğrafı çek" : "Take Aura Photo", () => RunRealVisualInspection(charId, ECharacterSign.AuraPhoto, back)),
                        (tr ? "Geri" : "Back", () => ShowInspectMenu(charId, returnNodeId))
                    });
                }),
                (tr ? "Geri" : "Back", back)
            });
        }

        private void RunRealVisualInspection(string charId, ECharacterSign sign, Action onDone)
        {
            var def = _pack.Characters.Characters.FirstOrDefault(c => c.Id == charId);
            if (def == null || !_state.Characters.TryGetValue(charId, out var cState))
            {
                onDone?.Invoke();
                return;
            }

            int cost = _pack.Manifest.Rules?.InspectionEnergyCost ?? 1;
            if (cost > 0 && _dayNight != null && _dayNight.DayActions < cost)
            {
                string noEnergy = _state.Language.Equals("tr", StringComparison.OrdinalIgnoreCase)
                    ? "Bugün enerjin kalmadı."
                    : "You're out of energy for today.";
                ShowLine("", noEnergy, false, onDone);
                return;
            }

            if (cost > 0 && _dayNight != null)
            {
                try { _dayNight.Act(); } catch { }
            }

            cState.CheckedSigns.Add(sign.ToString());

            var soData = _signFactory.GetOrBuild(_pack, def, cState.IsVisitor, _assets);
            if (soData != null && _dialogView != null)
            {
                _isShowingSign = true;
                _isShowingLine = false;
                _lastAdvanceTime = Time.unscaledTime;
                _afterLineOrSignAction = () =>
                {
                    // Short non-spoiler reaction after player visually inspects the sign
                    string reaction = null;
                    if (def.InspectionReactions != null && def.InspectionReactions.TryGetValue(sign.ToString(), out var rDict))
                        reaction = LocalizationHelper.Resolve(rDict, _state.Language, _pack.Manifest.DefaultLanguage);

                    if (!string.IsNullOrWhiteSpace(reaction))
                        ShowLine(def.DisplayName, reaction, false, onDone);
                    else
                        onDone?.Invoke();
                };

                try
                {
                    _dialogView.ShowSign(soData, sign);
                    return;
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[ScenarioEngine] ShowSign error: {ex.Message}");
                    _isShowingSign = false;
                }
            }

            onDone?.Invoke();
        }

        private void RunRealShotgunSequence(string charId, string cancelNodeId)
        {
            if (!_state.Characters.TryGetValue(charId, out var cState))
            {
                Finish();
                return;
            }

            bool tr = _state.Language.Equals("tr", StringComparison.OrdinalIgnoreCase);
            _gun ??= UnityEngine.Object.FindObjectOfType<Gun>(true);
            try { _gun?.LoadGun(); } catch { }

            ShowNativeOptions(new List<(string, Action)>
            {
                (tr ? $"Ateş et ({cState.DisplayName})" : $"Pull the trigger ({cState.DisplayName})", () =>
                {
                    cState.IsAlive = false;
                    cState.WasShotByPlayer = true;
                    try
                    {
                        if (_gun != null) _gun.Shot();
                        else DialogCommandsInstance.Sound("Player_gun_shoot");
                    }
                    catch
                    {
                        try { DialogCommandsInstance.Sound("Player_gun_shoot"); } catch { }
                    }
                    ScenarioEngineMod.Instance?.RefreshRoomGuestVisual(_pack.Manifest.Id, charId);
                    Finish();
                }),
                (tr ? "Silahı indir" : "Lower the shotgun", () =>
                {
                    try { _gun?.HideGun(); } catch { }
                    ExecuteNode(_graph.FindNode(cancelNodeId));
                })
            });
        }

        private void ShowSplitAdmitPicker(string nextNodeId)
        {
            bool tr = _state.Language.Equals("tr", StringComparison.OrdinalIgnoreCase);
            var list = new List<(string, Action)>();
            foreach (var c in _pack.Characters.Characters)
            {
                string id = c.Id;
                bool picked = _splitSelection.TryGetValue(id, out var v) && v;
                list.Add(($"{(picked ? "[+]" : "[-]")} {c.DisplayName}", () =>
                {
                    _splitSelection[id] = !picked;
                    ShowSplitAdmitPicker(nextNodeId);
                }));
            }
            list.Add((tr ? "Onayla" : "Confirm", () =>
            {
                foreach (var c in _state.Characters.Values)
                    c.IsAdmitted = _splitSelection.TryGetValue(c.Id, out var picked) && picked;
                _state.DoorEncounterCompleted = true;
                ExecuteNode(_graph.FindNode(nextNodeId));
            }));
            ShowNativeOptions(list);
        }

        private void ApplyEffects(List<NodeEffect> effects)
        {
            if (effects == null) return;
            foreach (var ef in effects)
            {
                if (ef == null || string.IsNullOrEmpty(ef.Type)) continue;
                switch (ef.Type.ToLowerInvariant())
                {
                    case "addtension":
                        if (int.TryParse(ef.Value, out int dt)) _state.Tension = Math.Clamp(_state.Tension + dt, 0, 5);
                        break;
                    case "settension":
                        if (int.TryParse(ef.Value, out int st)) _state.Tension = Math.Clamp(st, 0, 5);
                        break;
                    case "setflag":
                        if (!string.IsNullOrEmpty(ef.Value)) _state.Flags.Add(ef.Value);
                        break;
                    case "clearflag":
                        if (!string.IsNullOrEmpty(ef.Value)) _state.Flags.Remove(ef.Value);
                        break;
                    case "markasked":
                        if (!string.IsNullOrEmpty(ef.Value)) _state.AskedTopics.Add(ef.Value);
                        break;
                    case "playsound":
                        if (!string.IsNullOrEmpty(ef.Value))
                            try { DialogCommandsInstance.Sound(ef.Value); } catch { }
                        break;
                    case "admitall":
                        foreach (var c in _state.Characters.Values) c.IsAdmitted = true;
                        _state.DoorEncounterCompleted = true;
                        break;
                    case "refuseall":
                        foreach (var c in _state.Characters.Values) c.IsAdmitted = false;
                        _state.DoorEncounterCompleted = true;
                        break;
                }
            }
        }

        private string ResolveSpeaker(PathwayNode node)
        {
            if (!string.IsNullOrWhiteSpace(node.SpeakerName)) return node.SpeakerName;
            if (!string.IsNullOrWhiteSpace(node.SpeakerId))
            {
                var def = _pack.Characters.Characters.FirstOrDefault(c => c.Id == node.SpeakerId);
                if (def != null) return def.DisplayName;
            }
            return "";
        }

        private void ShowLine(string speaker, string body, bool autoTransitionToChoice, Action afterLine)
        {
            string formatted = string.IsNullOrEmpty(speaker) ? body : $"{speaker}:\n{body}";
            var loc = MakeLocalizedLine(formatted);
            _currentLocLine = loc;
            _isShowingLine = true;
            _lineTypingComplete = false;
            _isDismissing = false;
            _lastAdvanceTime = Time.unscaledTime;
            _afterLineOrSignAction = afterLine;

            try
            {
                if (_optionsView != null) _optionsView.lastSeenLine = loc;
                _lineView.RunLine(loc, (Il2CppSystem.Action)(() =>
                {
                    _lineTypingComplete = true;
                    if (autoTransitionToChoice && _isActive && _isShowingLine && !_isDismissing)
                    {
                        _isShowingLine = false;
                        var next = _afterLineOrSignAction;
                        _afterLineOrSignAction = null;
                        next?.Invoke();
                    }
                }));
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[ScenarioEngine] RunLine error: {ex}");
                Finish();
            }
        }

        private void ShowNativeOptions(List<(string label, Action action)> choices)
        {
            if (!_isActive || _optionsView == null) return;
            _isShowingLine = false;
            _isDismissing = false;

            var arr = new Il2CppReferenceArray<DialogueOption>(choices.Count);
            for (int i = 0; i < choices.Count; i++)
            {
                var opt = new DialogueOption();
                opt.DialogueOptionID = i;
                opt.TextID = $"ninah_opt_{i}";
                opt.IsAvailable = true;
                opt.Line = MakeLocalizedLine(choices[i].label);
                arr[i] = opt;
            }

            try
            {
                if (_currentLocLine != null) _optionsView.lastSeenLine = _currentLocLine;
                _optionsView.RunOptions(arr, (Il2CppSystem.Action<int>)((int selected) =>
                {
                    if (_isActive && selected >= 0 && selected < choices.Count)
                        choices[selected].action?.Invoke();
                }));
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[ScenarioEngine] RunOptions error: {ex}");
                Finish();
            }
        }

        private static LocalizedLine MakeLocalizedLine(string text)
        {
            var attrs = new Il2CppSystem.Collections.Generic.List<MarkupAttribute>();
            var parsed = new MarkupParseResult(text, attrs);
            var line = new LocalizedLine();
            line.TextID = "ninah_dyn";
            line.RawText = text;
            line.Text = parsed;
            return line;
        }

        public void Finish()
        {
            _isActive = false;
            _isShowingLine = false;
            _isShowingSign = false;
            _isDismissing = false;
            _appliedSprite = null;

            try { _dialogView?.StopShowingSign(); } catch { }
            try
            {
                if (_hasSavedRect && _dialogView?._character?.Image != null)
                {
                    var rt = _dialogView._character.Image.rectTransform;
                    rt.anchoredPosition = _savedAnchorPos;
                    rt.sizeDelta = _savedSizeDelta;
                    rt.localScale = _savedLocalScale;
                    _hasSavedRect = false;
                }
                if (_lineView != null)
                {
                    _lineView.requestInterrupt = _savedRequestInterrupt;
                    _lineView.DialogueComplete();
                }
                _optionsView?.DialogueComplete();
                _dialogView?.EndDialog();
            }
            catch { }

            _onFinished?.Invoke();
        }
    }
}
