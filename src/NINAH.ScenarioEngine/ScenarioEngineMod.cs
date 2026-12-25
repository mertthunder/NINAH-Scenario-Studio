using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2Cpp_Code.Characters;
using Il2Cpp_Code.DialogSystem;
using Il2Cpp_Code.Events;
using Il2Cpp_Code.Infrastructure.DataModel.Models.GameSave;
using Il2Cpp_Code.Infrastructure.DayNight;
using Il2Cpp_Code.Infrastructure.Rooms;
using Il2Cpp_Code.Rooms;
using Il2CppYarn.Unity;
using MelonLoader;
using NINAH.ScenarioKit.Shared;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;

[assembly: MelonInfo(typeof(NINAH.ScenarioEngine.ScenarioEngineMod), "NINAH Scenario Engine", "1.0.0", "mrt")]
[assembly: MelonGame("Trioskaz", "NoImNotAHuman")]

namespace NINAH.ScenarioEngine
{
    public class ScenarioEngineMod : MelonMod
    {
        public static ScenarioEngineMod Instance;

        private readonly PackRegistry _registry = new();
        private readonly AssetManager _assets = new();
        private readonly SignDataFactory _signFactory = new();
        private readonly NativeDialogBridge _dialogBridge = new();
        private readonly NativeRoomBridge _roomBridge = new();
        private readonly DoorWhisperBridge _whisperBridge = new();

        private readonly HashSet<string> _triggeredPackIds = new();
        private readonly Dictionary<string, (ScenarioPackBundle pack, PackRunState state)> _activePacks = new();

        private int _currentNight = 1;
        private int _forcedComboIndex = -1;
        private bool _armedForDoor;
        private ScenarioPackBundle _armedPack;

        private bool _interceptNextStart;
        private bool _pendingIsRoom;
        private string _pendingPackId;
        private string _pendingCharId;

        private DialogView _pendingDialogView;
        private DialogView _cachedDialogView;
        private CharacterSOData _cachedDummySO;
        private DayNightController _dayNight;
        private RoomsManager _roomsManager;
        private ARoom _currentRoom;

        public override void OnInitializeMelon()
        {
            Instance = this;
            MelonLogger.Msg("======================================================");
            MelonLogger.Msg("[ScenarioEngine] NINAH Scenario Engine v1.0.0 by mrt");
            MelonLogger.Msg($"[ScenarioEngine] Packs Dir: {_registry.PacksDirectory}");
            MelonLogger.Msg("[ScenarioEngine] Hotkeys: F9 Re-arm | F10 Combo | F7 Layout | F8 Reload");
            MelonLogger.Msg("======================================================");
            _registry.ReloadAll();
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            _assets.ClearAll();
            _signFactory.Clear();
            _roomBridge.ClearSpawns();

            if (sceneName == "s1_GameScene")
            {
                _registry.ReloadAll();
                _currentRoom = null;
                _triggeredPackIds.Clear();
                _activePacks.Clear();
                _currentNight = 1;
                ArmNextPackForNight(1);
            }
            else if (sceneName == "s0_MainMenuScene")
            {
                _armedForDoor = false;
                _interceptNextStart = false;
            }
        }

        private void ArmNextPackForNight(int night)
        {
            var pack = _registry.PickPackForNight(night, _triggeredPackIds);
            _armedPack = pack;
            _armedForDoor = pack != null;
            if (pack != null)
                MelonLogger.Msg($"[ScenarioEngine] Armed pack '{pack.Manifest.Name}' for Night {night} first guest.");
        }

        public override void OnUpdate()
        {
            try
            {
                if (_dialogBridge.IsActive)
                    _dialogBridge.EnsurePortraitLocked();

                if (_dialogBridge.NeedsAdvanceInput)
                {
                    bool mouse = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
                    bool key = Keyboard.current != null &&
                               (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame);
                    if (mouse || key)
                        _dialogBridge.HandleAdvanceInput();
                }

                var kb = Keyboard.current;
                if (kb == null) return;

                if (kb.f9Key.wasPressedThisFrame)
                {
                    var pack = _registry.GetDefaultPack();
                    if (pack != null)
                    {
                        _triggeredPackIds.Remove(pack.Manifest.Id);
                        _armedPack = pack;
                        _armedForDoor = true;
                        MelonLogger.Msg($"[ScenarioEngine] Re-armed '{pack.Manifest.Name}' for next door guest.");
                    }
                }
                else if (kb.f10Key.wasPressedThisFrame)
                {
                    var pack = _armedPack ?? _registry.GetDefaultPack();
                    int max = pack != null ? Math.Max(1, 1 << Math.Min(pack.Characters.Characters.Count, 8)) : 2;
                    _forcedComboIndex = (_forcedComboIndex + 2) % (max + 1) - 1;
                    MelonLogger.Msg($"[ScenarioEngine] Next combo override: {(_forcedComboIndex < 0 ? "WEIGHTED RANDOM" : $"bitmask={_forcedComboIndex}")}");
                }
                else if (kb.f7Key.wasPressedThisFrame)
                {
                    foreach (var kv in _activePacks.Values)
                        kv.state.SplitRoomLayout = !kv.state.SplitRoomLayout;
                    MelonLogger.Msg("[ScenarioEngine] Toggled Together/Split room seating layout.");
                    if (_currentRoom != null)
                        _roomBridge.OnRoomEntered(_currentRoom, _activePacks, _assets);
                }
                else if (kb.f8Key.wasPressedThisFrame)
                {
                    _assets.ClearAll();
                    _registry.ReloadAll();
                    MelonLogger.Msg("[ScenarioEngine] Hot-reloaded all scenario packs, art, and audio.");
                    if (_currentRoom != null)
                        _roomBridge.OnRoomEntered(_currentRoom, _activePacks, _assets);
                }
            }
            catch { }
        }

        public void OnDialogViewStartDialogPrefix(DialogView view, CharacterSOData character, string nodeName, EDialogOverlayType overlayType)
        {
            if (view != null) _cachedDialogView = view;
            if (character != null && _cachedDummySO == null) _cachedDummySO = character;

            if (_pendingIsRoom && nodeName != null && nodeName.StartsWith("ninah_pack_room_"))
            {
                _interceptNextStart = true;
                _pendingDialogView = view;
                return;
            }

            _interceptNextStart = false;
            if (!_armedForDoor || _armedPack == null || overlayType != EDialogOverlayType.Peephole)
                return;

            if (_armedPack.Manifest.Trigger?.SkipTutorialCharacters != false && character != null &&
                (character.CharacterType == ECharacterType.Neighbour ||
                 character.CharacterType == ECharacterType.TV ||
                 character.CharacterType == ECharacterType.Phone))
                return;

            _armedForDoor = false;
            _pendingIsRoom = false;
            _interceptNextStart = true;
            _pendingDialogView = view;
        }

        public bool TryHijackDialogueRunnerStart(DialogueRunner runner)
        {
            if (!_interceptNextStart || _pendingDialogView == null || runner != _pendingDialogView._fakeDialogRunner)
                return false;

            _interceptNextStart = false;

            if (_pendingIsRoom)
            {
                _pendingIsRoom = false;
                if (_activePacks.TryGetValue(_pendingPackId, out var entry))
                {
                    var def = entry.pack.Characters.Characters.FirstOrDefault(c => c.Id == _pendingCharId);
                    var graph = def != null && !string.IsNullOrEmpty(def.RoomGraphId) &&
                                entry.pack.Pathways.Graphs.TryGetValue(def.RoomGraphId, out var g)
                        ? g
                        : null;

                    if (graph != null)
                    {
                        entry.state.Language = DetectActivePackLanguage(entry.pack);
                        _dialogBridge.StartGraph(_pendingDialogView, entry.pack, entry.state, graph, _assets, _signFactory, _dayNight,
                            true, _pendingCharId, () =>
                            {
                                try { _currentRoom?.View?.TryCast<ARoomView>()?.OnDialogHidden(true, false); } catch { }
                            });
                        return true;
                    }
                }
                return false;
            }

            var pack = _armedPack;
            if (pack == null || !pack.Pathways.Graphs.TryGetValue("door", out var doorGraph))
                return false;

            var runState = new PackRunState();
            runState.BindEnergyProvider(() => _dayNight != null ? _dayNight.DayActions : 2);
            runState.InitializeForPack(pack, _forcedComboIndex);
            runState.Language = DetectActivePackLanguage(pack);
            _triggeredPackIds.Add(pack.Manifest.Id);
            _activePacks[pack.Manifest.Id] = (pack, runState);

            MelonLogger.Msg($"[ScenarioEngine] Launching door scenario '{pack.Manifest.Name}' | Combo={runState.GetComboCode(pack)} (mask={runState.ComboBitmask}) | Lang={runState.Language}");

            _dialogBridge.StartGraph(_pendingDialogView, pack, runState, doorGraph, _assets, _signFactory, _dayNight,
                false, "", () =>
                {
                    MelonLogger.Msg($"[ScenarioEngine] Door encounter completed for '{pack.Manifest.Name}'.");
                    _whisperBridge.RefreshNightWhispers(_roomsManager, ETimeOfDay.Night, _activePacks, _assets);
                });

            return true;
        }

        private static string DetectActivePackLanguage(ScenarioPackBundle pack)
        {
            try
            {
                string gameCode = LocalizationSettings.SelectedLocale?.Identifier.Code;
                if (!string.IsNullOrWhiteSpace(gameCode))
                    return LocalizationHelper.MatchSupportedLanguage(gameCode, pack.Manifest);
            }
            catch { }
            return pack.Manifest.DefaultLanguage ?? "en";
        }

        public void StartRoomDialog(ARoom room, string packId, string charId)
        {
            if (_dialogBridge.IsActive) return;
            if (!_activePacks.TryGetValue(packId, out var entry)) return;
            if (!entry.state.Characters.TryGetValue(charId, out var rt) || !rt.IsAlive) return;

            var dv = _cachedDialogView != null ? _cachedDialogView : UnityEngine.Object.FindObjectOfType<DialogView>(true);
            if (dv == null) return;

            var roomView = room?.View?.TryCast<ARoomView>();
            CharacterSOData dummy = _cachedDummySO;
            if (dummy == null && roomView?.CharacterViews != null)
                foreach (var cv in roomView.CharacterViews)
                    if (cv?.Data != null) { dummy = cv.Data; break; }

            _pendingIsRoom = true;
            _pendingPackId = packId;
            _pendingCharId = charId;

            try
            {
                roomView?.OnDialogShowed();
                dv.StartDialog(dummy, $"ninah_pack_room_{packId}_{charId}", EDialogOverlayType.None, room?.LinkedCamera,
                    new DialogViewData(DialogView.USUAL_DIALOG_X_POSITION), false);
            }
            catch (Exception ex)
            {
                _pendingIsRoom = false;
                roomView?.OnDialogHidden(true, false);
                MelonLogger.Error($"[ScenarioEngine] Failed opening room dialog: {ex.Message}");
            }
        }

        public void RefreshRoomGuestVisual(string packId, string charId)
        {
            if (_activePacks.TryGetValue(packId, out var entry))
                _roomBridge.RefreshGuestVisual(entry.pack, entry.state, charId, _assets);
        }

        public void EnsurePortraitAfterStart()
        {
            if (_dialogBridge.IsActive) _dialogBridge.EnsurePortraitLocked();
        }

        public void OnNightStarted(DayNightController ctrl, bool isFromSave)
        {
            _dayNight = ctrl;
            _currentNight = Math.Max(1, ctrl.Day);
            if (!isFromSave)
                ArmNextPackForNight(_currentNight);
            _whisperBridge.RefreshNightWhispers(_roomsManager, ETimeOfDay.Night, _activePacks, _assets);
        }

        public void OnDayStarted(DayNightController ctrl)
        {
            _dayNight = ctrl;
            foreach (var entry in _activePacks.Values)
                entry.state.ProcessOvernightRule(entry.pack);
        }

        public void OnRoomEntered(RoomsManager mgr, ARoom room)
        {
            _roomsManager = mgr;
            _currentRoom = room;
            _roomBridge.OnRoomEntered(room, _activePacks, _assets);
        }

        public void OnRoomLeft()
        {
            _currentRoom = null;
            _roomBridge.ClearSpawns();
        }

        public void OnRoomViewEnter() => _roomBridge.EnsureAllActive();

        public void OnReinitWhispers(RoomsManager mgr, ETimeOfDay timeOfDay)
        {
            _roomsManager = mgr;
            _whisperBridge.RefreshNightWhispers(mgr, timeOfDay, _activePacks, _assets);
        }

        public void OnGameSaved()
        {
            var blob = new EngineSaveBlob { TriggeredPackIds = new HashSet<string>(_triggeredPackIds) };
            foreach (var kv in _activePacks)
                blob.ActivePackStates[kv.Key] = kv.Value.state;
            EngineSaveStore.Save(blob);
        }

        public void OnGameLoaded()
        {
            var blob = EngineSaveStore.Load();
            _triggeredPackIds.Clear();
            foreach (var id in blob.TriggeredPackIds) _triggeredPackIds.Add(id);

            _activePacks.Clear();
            foreach (var kv in blob.ActivePackStates)
            {
                var pack = _registry.LoadedPacks.FirstOrDefault(p => p.Manifest.Id == kv.Key);
                if (pack == null) continue;
                kv.Value.BindEnergyProvider(() => _dayNight != null ? _dayNight.DayActions : 2);
                _activePacks[kv.Key] = (pack, kv.Value);
            }
        }
    }

    [HarmonyPatch(typeof(DialogView), nameof(DialogView.StartDialog))]
    public static class Patch_Engine_StartDialog
    {
        public static void Prefix(DialogView __instance, CharacterSOData character, string nodeName, EDialogOverlayType overlayType)
            => ScenarioEngineMod.Instance?.OnDialogViewStartDialogPrefix(__instance, character, nodeName, overlayType);

        public static void Postfix() => ScenarioEngineMod.Instance?.EnsurePortraitAfterStart();
    }

    [HarmonyPatch(typeof(DialogueRunner), nameof(DialogueRunner.StartDialogue))]
    public static class Patch_Engine_StartDialogue
    {
        public static bool Prefix(DialogueRunner __instance)
            => ScenarioEngineMod.Instance == null || !ScenarioEngineMod.Instance.TryHijackDialogueRunnerStart(__instance);
    }

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.InitNewNight))]
    public static class Patch_Engine_InitNewNight
    {
        public static void Postfix(DayNightController __instance, bool isFromSaveData)
            => ScenarioEngineMod.Instance?.OnNightStarted(__instance, isFromSaveData);
    }

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.InitNewDay))]
    public static class Patch_Engine_InitNewDay
    {
        public static void Postfix(DayNightController __instance)
            => ScenarioEngineMod.Instance?.OnDayStarted(__instance);
    }

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.OnSave))]
    public static class Patch_Engine_OnSave
    {
        public static void Postfix() => ScenarioEngineMod.Instance?.OnGameSaved();
    }

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.OnSaveDataLoad))]
    public static class Patch_Engine_OnSaveDataLoad
    {
        public static void Postfix(IGameSaveDataHandler saver) => ScenarioEngineMod.Instance?.OnGameLoaded();
    }

    [HarmonyPatch(typeof(RoomsManager), nameof(RoomsManager.OnRoomEntered))]
    public static class Patch_Engine_RoomEntered
    {
        public static void Postfix(RoomsManager __instance, ARoom room)
            => ScenarioEngineMod.Instance?.OnRoomEntered(__instance, room);
    }

    [HarmonyPatch(typeof(RoomsManager), nameof(RoomsManager.OnRoomLeft))]
    public static class Patch_Engine_RoomLeft
    {
        public static void Postfix() => ScenarioEngineMod.Instance?.OnRoomLeft();
    }

    [HarmonyPatch(typeof(RoomsManager), nameof(RoomsManager.ReinitWhispers))]
    public static class Patch_Engine_ReinitWhispers
    {
        public static void Postfix(RoomsManager __instance, ETimeOfDay currentTimeOfDay)
            => ScenarioEngineMod.Instance?.OnReinitWhispers(__instance, currentTimeOfDay);
    }

    [HarmonyPatch(typeof(ARoomView), nameof(ARoomView.Enter))]
    public static class Patch_Engine_ARoomViewEnter
    {
        public static void Postfix() => ScenarioEngineMod.Instance?.OnRoomViewEnter();
    }
}
