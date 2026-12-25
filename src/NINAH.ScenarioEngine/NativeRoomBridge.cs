using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp_Code.Characters;
using Il2Cpp_Code.Infrastructure.Rooms;
using Il2Cpp_Code.Rooms;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using NINAH.ScenarioKit.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace NINAH.ScenarioEngine
{
    /// <summary>
    /// Generic physical room spawner for any ScenarioPackBundle.
    /// Places seated character sprites using exact pack normalized anchors, wires native UIButton hover+click,
    /// and swaps killed guests to native Trash Bag (Human) or gender-filtered Corpse / custom Corpse PNG (Visitor).
    /// </summary>
    public class NativeRoomBridge
    {
        private readonly Dictionary<string, GameObject> _spawnedObjects = new();
        private readonly Dictionary<string, UIButton> _spawnedButtons = new();
        private readonly Dictionary<string, Sprite> _currentSprites = new();

        private ARoomView _lastRoomView;
        private Il2CppReferenceArray<UIButton> _originalUiButtons;

        private Sprite _nativeTrashBag;
        private Sprite _nativeMaleCorpse;
        private Sprite _nativeFemaleCorpse;

        public void OnRoomEntered(
            ARoom room,
            Dictionary<string, (ScenarioPackBundle pack, PackRunState state)> activePacks,
            AssetManager assets)
        {
            ClearSpawns();
            if (room == null) return;
            var roomView = room.View?.TryCast<ARoomView>();
            if (roomView == null) return;

            HarvestVanillaDeathSprites(roomView);

            var entries = new List<(ScenarioPackBundle pack, PackRunState state, CharacterDef def, RuntimeCharacterState rt)>();
            foreach (var kv in activePacks)
            {
                var (pack, state) = kv.Value;
                if (!state.DoorEncounterCompleted) continue;
                foreach (var def in pack.Characters.Characters)
                {
                    if (!state.Characters.TryGetValue(def.Id, out var rt)) continue;
                    if (rt.IsAdmitted && state.GetAssignedRoom(def) == room.RoomType)
                        entries.Add((pack, state, def, rt));
                }
            }
            if (entries.Count == 0) return;

            var donor = FindDonorTemplate(roomView);
            if (donor == null) return;

            _lastRoomView = roomView;
            _originalUiButtons = roomView._uiButtons;
            Transform parent = donor.transform.parent;

            entries.Sort((a, b) => (a.def.Placement?.ZOrder ?? 0).CompareTo(b.def.Placement?.ZOrder ?? 0));
            var addedButtons = new List<UIButton>();

            foreach (var item in entries)
            {
                string key = $"{item.pack.Manifest.Id}:{item.def.Id}";
                try
                {
                    bool donorActive = donor.gameObject.activeSelf;
                    if (donorActive) donor.gameObject.SetActive(false);

                    var clone = UnityEngine.Object.Instantiate(donor.gameObject, parent);
                    clone.name = $"ScenarioGuest_{item.pack.Manifest.Id}_{item.def.Id}";

                    if (donorActive) donor.gameObject.SetActive(true);

                    var ctrls = clone.GetComponentsInChildren<CharacterRoomObjectView>(true);
                    if (ctrls != null)
                        foreach (var c in ctrls) if (c != null) UnityEngine.Object.DestroyImmediate(c);

                    clone.SetActive(true);

                    Sprite sp = ResolveGuestSprite(item.pack, item.def, item.rt, assets);
                    var anchor = item.rt.IsAlive
                        ? (item.def.Placement?.AliveAnchor ?? new NormalizedRect(0.56f, 0.14f, 0.84f, 0.62f))
                        : (item.def.Placement?.DeadAnchor ?? new NormalizedRect(0.58f, 0.12f, 0.82f, 0.44f));

                    ApplyRectAndSprite(clone, sp, anchor, item.rt.IsAlive);

                    var btn = clone.GetComponent<UIButton>() ?? clone.GetComponentInChildren<UIButton>(true);
                    if (btn != null)
                    {
                        if (btn._image != null)
                        {
                            btn._image.sprite = sp;
                            btn._image.overrideSprite = sp;
                            btn._image.preserveAspect = true;
                            btn._image.color = Color.white;
                        }
                        string capPackId = item.pack.Manifest.Id;
                        string capCharId = item.def.Id;
                        var capRoom = room;
                        btn.enabled = item.rt.IsAlive;
                        btn.Init(item.rt.IsAlive ? 1 : 0);
                        btn.SetAction((Il2CppSystem.Action)(() =>
                        {
                            ScenarioEngineMod.Instance?.StartRoomDialog(capRoom, capPackId, capCharId);
                        }));
                        if (item.rt.IsAlive)
                        {
                            addedButtons.Add(btn);
                            _spawnedButtons[key] = btn;
                        }
                    }

                    clone.transform.SetAsLastSibling();
                    _spawnedObjects[key] = clone;
                    _currentSprites[key] = sp;
                }
                catch (Exception ex)
                {
                    MelonLogger.Error($"[ScenarioEngine] Failed spawning '{key}': {ex.Message}");
                }
            }

            if (addedButtons.Count > 0)
            {
                int orig = _originalUiButtons?.Length ?? 0;
                var merged = new Il2CppReferenceArray<UIButton>(orig + addedButtons.Count);
                for (int i = 0; i < orig; i++) merged[i] = _originalUiButtons[i];
                for (int i = 0; i < addedButtons.Count; i++) merged[orig + i] = addedButtons[i];
                roomView._uiButtons = merged;
            }
        }

        public void RefreshGuestVisual(ScenarioPackBundle pack, PackRunState state, string charId, AssetManager assets)
        {
            string key = $"{pack.Manifest.Id}:{charId}";
            if (!_spawnedObjects.TryGetValue(key, out var go) || go == null) return;
            var def = pack.Characters.Characters.FirstOrDefault(c => c.Id == charId);
            if (def == null || !state.Characters.TryGetValue(charId, out var rt)) return;

            Sprite sp = ResolveGuestSprite(pack, def, rt, assets);
            var anchor = rt.IsAlive
                ? (def.Placement?.AliveAnchor ?? new NormalizedRect(0.56f, 0.14f, 0.84f, 0.62f))
                : (def.Placement?.DeadAnchor ?? new NormalizedRect(0.58f, 0.12f, 0.82f, 0.44f));

            ApplyRectAndSprite(go, sp, anchor, rt.IsAlive);
            _currentSprites[key] = sp;

            if (!rt.IsAlive && _spawnedButtons.TryGetValue(key, out var btn) && btn != null)
            {
                btn.Init(0);
                btn.enabled = false;
            }
        }

        public void EnsureAllActive()
        {
            foreach (var kv in _spawnedObjects)
            {
                if (kv.Value == null) continue;
                if (!kv.Value.activeSelf) kv.Value.SetActive(true);
                if (_currentSprites.TryGetValue(kv.Key, out var sp) && sp != null)
                {
                    var imgs = kv.Value.GetComponentsInChildren<Image>(true);
                    if (imgs != null)
                        foreach (var im in imgs)
                            if (im != null && im.sprite != sp) { im.sprite = sp; im.overrideSprite = sp; }
                }
            }
        }

        public void ClearSpawns()
        {
            try
            {
                if (_lastRoomView != null && _originalUiButtons != null)
                    _lastRoomView._uiButtons = _originalUiButtons;
            }
            catch { }

            foreach (var go in _spawnedObjects.Values)
                if (go != null) UnityEngine.Object.Destroy(go);

            _spawnedObjects.Clear();
            _spawnedButtons.Clear();
            _currentSprites.Clear();
            _lastRoomView = null;
            _originalUiButtons = null;
        }

        private void HarvestVanillaDeathSprites(ARoomView roomView)
        {
            try
            {
                var views = roomView.CharacterViews;
                if (views == null) return;
                foreach (var cv in views)
                {
                    if (cv == null || cv.States == null) continue;
                    bool isFemale = cv.Data != null && SignDataFactory.FemaleVanillaTypes.Contains(cv.Data.CharacterType);
                    foreach (var st in cv.States)
                    {
                        if (st == null || st.Sprite == null) continue;
                        if (_nativeTrashBag == null && st.Name == ERoomPeopleState.Bags)
                            _nativeTrashBag = st.Sprite;
                        if (st.Name == ERoomPeopleState.Corpse)
                        {
                            if (!isFemale && _nativeMaleCorpse == null) _nativeMaleCorpse = st.Sprite;
                            if (isFemale && _nativeFemaleCorpse == null) _nativeFemaleCorpse = st.Sprite;
                        }
                    }
                }
            }
            catch { }
        }

        private Sprite ResolveGuestSprite(ScenarioPackBundle pack, CharacterDef def, RuntimeCharacterState rt, AssetManager assets)
        {
            if (rt.IsAlive)
                return assets.LoadSprite(pack.FolderPath, def.Art?.SitSprite)
                       ?? assets.LoadSprite(pack.FolderPath, def.Art?.TalkPortrait)
                       ?? assets.LoadSprite(pack.FolderPath, pack.Manifest.DoorStage?.SpritePath);

            if (!rt.IsVisitor)
                return _nativeTrashBag ?? assets.LoadSprite(pack.FolderPath, def.Art?.CorpseSprite);

            var customCorpse = assets.LoadSprite(pack.FolderPath, def.Art?.CorpseSprite);
            if (customCorpse != null) return customCorpse;

            bool wantFemale = string.Equals(def.GenderPool, "female", StringComparison.OrdinalIgnoreCase);
            return (wantFemale ? _nativeFemaleCorpse : _nativeMaleCorpse)
                   ?? _nativeMaleCorpse ?? _nativeFemaleCorpse ?? _nativeTrashBag;
        }

        private static void ApplyRectAndSprite(GameObject go, Sprite sp, NormalizedRect anchor, bool raycast)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(anchor.MinX, anchor.MinY);
                rt.anchorMax = new Vector2(anchor.MaxX, anchor.MaxY);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = Vector3.one;
                rt.localRotation = Quaternion.identity;
            }
            var imgs = go.GetComponentsInChildren<Image>(true);
            if (imgs != null)
            {
                foreach (var im in imgs)
                {
                    if (im == null) continue;
                    im.sprite = sp;
                    im.overrideSprite = sp;
                    im.preserveAspect = true;
                    im.raycastTarget = raycast;
                    im.enabled = true;
                    im.color = Color.white;
                    if (im.gameObject != go)
                    {
                        var crt = im.rectTransform;
                        crt.anchorMin = Vector2.zero;
                        crt.anchorMax = Vector2.one;
                        crt.offsetMin = Vector2.zero;
                        crt.offsetMax = Vector2.zero;
                    }
                }
            }
        }

        private static CharacterRoomObjectView FindDonorTemplate(ARoomView roomView)
        {
            var views = roomView.CharacterViews;
            if (views == null) return null;
            foreach (var v in views) if (v != null && v.GetComponent<UIButton>() != null) return v;
            foreach (var v in views) if (v != null) return v;
            return null;
        }
    }
}
