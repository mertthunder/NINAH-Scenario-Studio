using System;
using System.Collections.Generic;
using Il2Cpp_Code.Characters;
using MelonLoader;
using NINAH.ScenarioKit.Shared;
using UnityEngine;

namespace NINAH.ScenarioEngine
{
    /// <summary>
    /// Creates real runtime CharacterSOData objects for any pack character so DialogView.ShowSign()
    /// opens genuine full-screen visual close-ups (Teeth, Moving Eyes, Hands, Armpits, Ears, Aura Photo)
    /// harvested from official vanilla pools or overridden by custom pack PNGs.
    /// </summary>
    public class SignDataFactory
    {
        private readonly Dictionary<string, CharacterSOData> _cache = new();
        private List<CharacterSOData> _vanillaPool;

        public static readonly HashSet<ECharacterType> FemaleVanillaTypes = new()
        {
            ECharacterType.Daughter,
            ECharacterType.Widow,
            ECharacterType.Greatmother,
            ECharacterType.Sexy,
            ECharacterType.Nun,
            ECharacterType.Mother,
            ECharacterType.Wifefema,
            ECharacterType.FortuneTeller,
            ECharacterType.Ballerina,
            ECharacterType.Alkonost,
            ECharacterType.Sirin,
            ECharacterType.Teacher
        };

        public static readonly HashSet<ECharacterType> NonGuestTypes = new()
        {
            ECharacterType.TV,
            ECharacterType.Phone,
            ECharacterType.Player,
            ECharacterType.Empty,
            ECharacterType.Neighbour,
            ECharacterType.Courier,
            ECharacterType.Host
        };

        public void Clear()
        {
            foreach (var so in _cache.Values)
                if (so != null) UnityEngine.Object.Destroy(so);
            _cache.Clear();
            _vanillaPool = null;
        }

        private void EnsureVanillaPool()
        {
            if (_vanillaPool != null && _vanillaPool.Count > 0) return;
            _vanillaPool = new List<CharacterSOData>();
            try
            {
                var all = Resources.FindObjectsOfTypeAll<CharacterSOData>();
                if (all != null)
                {
                    foreach (var so in all)
                    {
                        if (so == null || NonGuestTypes.Contains(so.CharacterType)) continue;
                        if (so._teethSpriteHuman != null || so._eyeSpriteHuman != null || so._handsSpriteHuman != null)
                            _vanillaPool.Add(so);
                    }
                }
                MelonLogger.Msg($"[ScenarioEngine] Indexed {_vanillaPool.Count} vanilla CharacterSOData assets for authentic visual signs.");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] Could not index vanilla CharacterSOData: {ex.Message}");
            }
        }

        public CharacterSOData GetOrBuild(ScenarioPackBundle pack, CharacterDef def, bool isVisitor, AssetManager assets)
        {
            EnsureVanillaPool();
            string key = $"{pack.Manifest.Id}:{def.Id}";
            if (!_cache.TryGetValue(key, out var so) || so == null)
            {
                so = ScriptableObject.CreateInstance<CharacterSOData>();
                so.hideFlags = HideFlags.HideAndDontSave;
                so.name = $"ScenarioSO_{pack.Manifest.Id}_{def.Id}";
                PopulateSigns(so, pack, def, assets);
                _cache[key] = so;
            }
            so.SetImposter(isVisitor);
            return so;
        }

        private void PopulateSigns(CharacterSOData target, ScenarioPackBundle pack, CharacterDef def, AssetManager assets)
        {
            var cfg = def.Signs ?? new CharacterSignsConfig();
            int seed = Math.Abs((pack.Manifest.Id + def.Id).GetHashCode());

            // Teeth
            var teethH = ResolveVanillaDonor(cfg.Teeth?.HumanSource ?? def.GenderPool, seed, x => x._teethSpriteHuman != null);
            var teethV = ResolveVanillaDonor(cfg.Teeth?.VisitorSource ?? def.GenderPool, seed + 1, x => x._teethSpriteImposter != null);
            target._teethSpriteHuman = TryCustomSprite(pack, cfg.Teeth?.HumanSource, assets) ?? teethH?._teethSpriteHuman;
            target._teethSpriteImposter = TryCustomSprite(pack, cfg.Teeth?.VisitorSource, assets) ?? teethV?._teethSpriteImposter;

            // Animated Eyes (CharacterEyeData)
            var eyeH = ResolveVanillaDonor(cfg.Eye?.HumanSource ?? def.GenderPool, seed + 2, x => x._eyeSpriteHuman != null);
            var eyeV = ResolveVanillaDonor(cfg.Eye?.VisitorSource ?? def.GenderPool, seed + 3, x => x._eyeSpriteImposter != null);
            target._eyeSpriteHuman = eyeH?._eyeSpriteHuman;
            target._eyeSpriteImposter = eyeV?._eyeSpriteImposter;

            // Hands
            var handH = ResolveVanillaDonor(cfg.Hands?.HumanSource ?? def.GenderPool, seed + 4, x => x._handsSpriteHuman != null);
            var handV = ResolveVanillaDonor(cfg.Hands?.VisitorSource ?? def.GenderPool, seed + 5, x => x._handsSpriteImposter != null);
            target._handsSpriteHuman = TryCustomSprite(pack, cfg.Hands?.HumanSource, assets) ?? handH?._handsSpriteHuman;
            target._handsSpriteImposter = TryCustomSprite(pack, cfg.Hands?.VisitorSource, assets) ?? handV?._handsSpriteImposter;

            // Armpits (AnimationData)
            var armH = ResolveVanillaDonor(cfg.Armpit?.HumanSource ?? def.GenderPool, seed + 6, x => x._armpitHuman != null);
            var armV = ResolveVanillaDonor(cfg.Armpit?.VisitorSource ?? def.GenderPool, seed + 7, x => x._armpitImposter != null);
            target._armpitHuman = armH?._armpitHuman;
            target._armpitImposter = armV?._armpitImposter;

            // Ears (AnimationData)
            var earH = ResolveVanillaDonor(cfg.Ear?.HumanSource ?? def.GenderPool, seed + 8, x => x._earHuman != null);
            var earV = ResolveVanillaDonor(cfg.Ear?.VisitorSource ?? def.GenderPool, seed + 9, x => x._earImposter != null);
            target._earHuman = earH?._earHuman;
            target._earImposter = earV?._earImposter;

            // Aura Photo
            var photoH = ResolveVanillaDonor(cfg.AuraPhoto?.HumanSource ?? def.GenderPool, seed + 10, x => x._photoHuman != null);
            var photoV = ResolveVanillaDonor(cfg.AuraPhoto?.VisitorSource ?? def.GenderPool, seed + 11, x => x._photoImposter != null);
            target._photoHuman = TryCustomSprite(pack, cfg.AuraPhoto?.HumanSource, assets) ?? photoH?._photoHuman;
            target._photoImposter = TryCustomSprite(pack, cfg.AuraPhoto?.VisitorSource, assets) ?? photoV?._photoImposter;
        }

        private Sprite TryCustomSprite(ScenarioPackBundle pack, string token, AssetManager assets)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            if (token.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
                return assets.LoadSprite(pack.FolderPath, token.Substring(7).Trim());
            return null;
        }

        private CharacterSOData ResolveVanillaDonor(string token, int seed, Func<CharacterSOData, bool> predicate)
        {
            if (_vanillaPool == null || _vanillaPool.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(token) && token.StartsWith("vanilla:", StringComparison.OrdinalIgnoreCase))
            {
                string typeName = token.Substring(8).Trim();
                if (Enum.TryParse<ECharacterType>(typeName, true, out var specific))
                {
                    foreach (var so in _vanillaPool)
                        if (so.CharacterType == specific && predicate(so)) return so;
                }
            }

            bool wantFemale = string.Equals(token, "vanilla_female", StringComparison.OrdinalIgnoreCase)
                              || string.Equals(token, "female", StringComparison.OrdinalIgnoreCase);
            bool wantMale = string.Equals(token, "vanilla_male", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(token, "male", StringComparison.OrdinalIgnoreCase);

            var filtered = new List<CharacterSOData>();
            foreach (var so in _vanillaPool)
            {
                if (!predicate(so)) continue;
                bool isFemale = FemaleVanillaTypes.Contains(so.CharacterType);
                if (wantFemale && !isFemale) continue;
                if (wantMale && isFemale) continue;
                filtered.Add(so);
            }

            if (filtered.Count == 0)
            {
                foreach (var so in _vanillaPool)
                    if (predicate(so)) filtered.Add(so);
            }

            if (filtered.Count == 0) return null;
            return filtered[Math.Abs(seed) % filtered.Count];
        }
    }
}
