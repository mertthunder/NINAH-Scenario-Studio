using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;

namespace NINAH.ScenarioEngine
{
    public class AssetManager
    {
        private readonly Dictionary<string, Texture2D> _textures = new();
        private readonly Dictionary<string, Sprite> _sprites = new();
        private readonly Dictionary<string, AudioClip> _clips = new();

        public void ClearAll()
        {
            foreach (var sp in _sprites.Values) if (sp != null) UnityEngine.Object.Destroy(sp);
            foreach (var tx in _textures.Values) if (tx != null) UnityEngine.Object.Destroy(tx);
            foreach (var ac in _clips.Values) if (ac != null) UnityEngine.Object.Destroy(ac);
            _sprites.Clear();
            _textures.Clear();
            _clips.Clear();
        }

        public Sprite LoadSprite(string packFolder, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(packFolder) || string.IsNullOrWhiteSpace(relativePath))
                return null;

            string fullPath = Path.Combine(packFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (_sprites.TryGetValue(fullPath, out var cached) && cached != null)
                return cached;

            if (!File.Exists(fullPath)) return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, bytes))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _textures[fullPath] = tex;
                _sprites[fullPath] = sp;
                return sp;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] Failed loading sprite '{fullPath}': {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Loads a standard 16-bit PCM WAV file directly into a Unity AudioClip without UnityWebRequest.
        /// Safely parses arbitrary RIFF subchunks (fmt, LIST, JUNK, data).
        /// </summary>
        public AudioClip LoadWavClip(string packFolder, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(packFolder) || string.IsNullOrWhiteSpace(relativePath))
                return null;

            string fullPath = Path.Combine(packFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (_clips.TryGetValue(fullPath, out var cached) && cached != null)
                return cached;

            if (!File.Exists(fullPath)) return null;

            try
            {
                byte[] wav = File.ReadAllBytes(fullPath);
                if (wav.Length < 44 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE")
                {
                    MelonLogger.Warning($"[ScenarioEngine] Not a valid RIFF/WAVE file: {fullPath}");
                    return null;
                }

                int channels = 1;
                int sampleRate = 22050;
                int bitsPerSample = 16;
                int dataOffset = -1;
                int dataSize = 0;

                int pos = 12;
                while (pos + 8 <= wav.Length)
                {
                    string chunkId = Encoding.ASCII.GetString(wav, pos, 4);
                    int chunkSize = BitConverter.ToInt32(wav, pos + 4);
                    pos += 8;
                    if (chunkSize < 0 || pos + chunkSize > wav.Length) break;

                    if (chunkId == "fmt " && chunkSize >= 16)
                    {
                        short audioFormat = BitConverter.ToInt16(wav, pos);
                        channels = BitConverter.ToInt16(wav, pos + 2);
                        sampleRate = BitConverter.ToInt32(wav, pos + 4);
                        bitsPerSample = BitConverter.ToInt16(wav, pos + 14);
                        if (audioFormat != 1 || bitsPerSample != 16)
                        {
                            MelonLogger.Warning($"[ScenarioEngine] WAV must be 16-bit PCM (format=1, bits=16): {fullPath}");
                            return null;
                        }
                    }
                    else if (chunkId == "data")
                    {
                        dataOffset = pos;
                        dataSize = chunkSize;
                        break;
                    }

                    pos += chunkSize + (chunkSize & 1);
                }

                if (dataOffset < 0 || dataSize <= 0) return null;

                int totalSamples = dataSize / 2;
                int samplesPerChannel = totalSamples / Math.Max(1, channels);
                var floats = new Il2CppStructArray<float>(totalSamples);
                for (int i = 0; i < totalSamples; i++)
                {
                    short sample = BitConverter.ToInt16(wav, dataOffset + i * 2);
                    floats[i] = sample / 32768f;
                }

                var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(fullPath), samplesPerChannel, channels, sampleRate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(floats, 0);
                _clips[fullPath] = clip;
                MelonLogger.Msg($"[ScenarioEngine] Loaded WAV '{relativePath}' ({samplesPerChannel / (float)sampleRate:F1}s, {sampleRate}Hz, {channels}ch)");
                return clip;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ScenarioEngine] WAV load error '{fullPath}': {ex.Message}");
                return null;
            }
        }
    }
}
