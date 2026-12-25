using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp_Code.Events;
using Il2Cpp_Code.Infrastructure.Rooms;
using Il2Cpp_Code.Rooms;
using MelonLoader;
using NINAH.ScenarioKit.Shared;

namespace NINAH.ScenarioEngine
{
    /// <summary>
    /// Hooks into No, I'm not a Human's native 3D spatial door whispering system
    /// (ARoomView.StartWhispering / WhispersAudioSource) so players hear a pack's baked muffled
    /// wooden-door WAV clip when standing close to their room's closed door at night.
    /// </summary>
    public class DoorWhisperBridge
    {
        public void RefreshNightWhispers(
            RoomsManager roomsManager,
            ETimeOfDay timeOfDay,
            Dictionary<string, (ScenarioPackBundle pack, PackRunState state)> activePacks,
            AssetManager assets)
        {
            if (roomsManager == null || timeOfDay != ETimeOfDay.Night) return;

            foreach (var kv in activePacks)
            {
                var (pack, state) = kv.Value;
                var audioCfg = pack.Manifest.NightDoorAudio;
                if (audioCfg == null || !audioCfg.Enabled || !audioCfg.PlayInsideRoomsAtNight) continue;
                if (!state.DoorEncounterCompleted) continue;

                var clip = assets.LoadWavClip(pack.FolderPath, audioCfg.ClipPath);
                if (clip == null) continue;

                // Group alive admitted characters by their assigned room
                var roomCounts = new Dictionary<ERoom, int>();
                foreach (var def in pack.Characters.Characters)
                {
                    if (!state.Characters.TryGetValue(def.Id, out var rt)) continue;
                    if (!rt.IsAdmitted || !rt.IsAlive) continue;
                    var roomType = state.GetAssignedRoom(def);
                    roomCounts[roomType] = roomCounts.TryGetValue(roomType, out int n) ? n + 1 : 1;
                }

                foreach (var rc in roomCounts)
                {
                    if (rc.Value < Math.Max(1, audioCfg.MinAliveGuestsInRoom)) continue;
                    try
                    {
                        var room = roomsManager.GetRoom(rc.Key);
                        var view = room?.View?.TryCast<ARoomView>();
                        if (view == null) continue;

                        if (view.WhispersAudioSource != null)
                        {
                            view.WhispersAudioSource.volume = Math.Clamp(audioCfg.Volume, 0.02f, 1.0f);
                            view.WhispersAudioSource.loop = true;
                        }
                        view.StartWhispering(clip, 0.5f);
                        MelonLogger.Msg($"[ScenarioEngine] Activated 3D night door whisper for '{pack.Manifest.Id}' on {rc.Key} (vol={audioCfg.Volume:F2}).");
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[ScenarioEngine] Whisper hook note on {rc.Key}: {ex.Message}");
                    }
                }
            }
        }
    }
}
