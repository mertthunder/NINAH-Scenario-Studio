using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

namespace NINAH.ScenarioStudio
{
    public class StageExtractResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public string CacheDir { get; set; } = "";
        public List<string> ExtractedStages { get; set; } = new();
    }

    /// <summary>
    /// Extracts real 1920x1080 in-game room and front-door peephole background PNGs directly
    /// from the user's OWN legally installed NoImNotAHuman_Data/sharedassets*.assets + .resS files
    /// into a local user cache (%LocalAppData%\NINAHScenarioStudio\GameStages\).
    /// Zero copyrighted game textures are ever stored inside the open-source repository.
    /// </summary>
    public static class GameStageExtractor
    {
        // Exact Texture2D asset names inside NoImNotAHuman_Data (sharedassets0 & sharedassets1)
        // Mapped to ScenarioEngine room identifiers.
        private static readonly Dictionary<string, string> TextureNameToStageFile = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Livingroom1_background"] = "BigRoom.png",
            ["Livingroom2_background"] = "Office.png",
            ["Kitchen_background"]     = "Kitchen.png",
            ["Bathroom_background"]    = "Bathroom.png",
            ["Utilityroom_background"] = "Pantry.png",
            ["Bedroom_background"]     = "Bedroom.png",
            ["Крыльцо улица 1"]        = "Door_porch.png",
            ["peepholeOverlay"]        = "Door_peephole.png"
        };

        public static string DefaultCacheDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NINAHScenarioStudio", "GameStages");

        public static List<string> GetCachedStages(string cacheDir = null)
        {
            cacheDir ??= DefaultCacheDir;
            var found = new List<string>();
            if (!Directory.Exists(cacheDir)) return found;
            foreach (var file in TextureNameToStageFile.Values)
            {
                if (File.Exists(Path.Combine(cacheDir, file)))
                    found.Add(file);
            }
            return found;
        }

        public static StageExtractResult ExtractFromGameDirectory(string gameDir, string cacheDir = null)
        {
            cacheDir ??= DefaultCacheDir;
            var res = new StageExtractResult { CacheDir = cacheDir };

            if (string.IsNullOrWhiteSpace(gameDir))
            {
                res.Message = "Game directory is not set.";
                return res;
            }

            string dataDir = Path.Combine(gameDir, "NoImNotAHuman_Data");
            if (!Directory.Exists(dataDir))
            {
                res.Message = $"Could not find NoImNotAHuman_Data inside '{gameDir}'.";
                return res;
            }

            Directory.CreateDirectory(cacheDir);
            var am = new AssetsManager();

            foreach (var assetsFileName in new[] { "sharedassets1.assets", "sharedassets0.assets" })
            {
                string assetsPath = Path.Combine(dataDir, assetsFileName);
                if (!File.Exists(assetsPath)) continue;

                try
                {
                    var inst = am.LoadAssetsFile(assetsPath, false);
                    var reader = inst.file.Reader;
                    var texInfos = inst.file.GetAssetsOfType(AssetClassID.Texture2D);

                    foreach (var info in texInfos)
                    {
                        try
                        {
                            long start = info.GetAbsoluteByteOffset(inst.file);
                            reader.Position = start;
                            string name = reader.ReadCountStringInt32();
                            reader.Align();

                            if (!TextureNameToStageFile.TryGetValue(name, out string outFileName))
                                continue;

                            long baseOff = reader.Position;
                            // Verified Unity 6000.3.10f1 Texture2D binary layout after aligned m_Name:
                            // +000: m_DownscaleFallback / m_IsAlphaChannelOptional / flags (4 bytes)
                            // +004: m_Width (int32)
                            // +008: m_Height (int32)
                            // +012: m_CompleteImageSize (int32)
                            // +016: m_MipsStripped (int32)
                            // +020: m_TextureFormat (int32)
                            // ...
                            // +092: m_StreamData.offset (uint64)
                            // +100: m_StreamData.size (uint32)
                            // +104: m_StreamData.path (aligned count string)
                            reader.Position = baseOff + 4;
                            int width = reader.ReadInt32();
                            int height = reader.ReadInt32();
                            int completeSize = reader.ReadInt32();
                            int mipsStripped = reader.ReadInt32();
                            var fmt = (TextureFormat)reader.ReadInt32();

                            if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
                                continue;

                            // Locate StreamingInfo at end of Texture2D record
                            reader.Position = baseOff + 92;
                            ulong streamOffset = reader.ReadUInt64();
                            uint streamSize = reader.ReadUInt32();
                            string streamPath = reader.ReadCountStringInt32();

                            byte[] rawTexBytes = null;
                            if (streamSize > 0 && !string.IsNullOrWhiteSpace(streamPath))
                            {
                                string resSName = Path.GetFileName(streamPath);
                                string resSFull = Path.Combine(dataDir, resSName);
                                if (File.Exists(resSFull))
                                {
                                    using var fs = new FileStream(resSFull, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                                    fs.Seek((long)streamOffset, SeekOrigin.Begin);
                                    rawTexBytes = new byte[streamSize];
                                    int read = fs.Read(rawTexBytes, 0, (int)streamSize);
                                    if (read < streamSize) rawTexBytes = null;
                                }
                            }
                            else if (completeSize > 0)
                            {
                                // Embedded image data fallback
                                reader.Position = baseOff + 88;
                                int dataLen = reader.ReadInt32();
                                if (dataLen > 0 && dataLen <= info.ByteSize)
                                    rawTexBytes = reader.ReadBytes(dataLen);
                            }

                            if (rawTexBytes == null || rawTexBytes.Length == 0)
                                continue;

                            byte[] bgra = TextureFile.DecodeManagedData(rawTexBytes, fmt, width, height, true, null);
                            if (bgra == null || bgra.Length < width * height * 4)
                                continue;

                            // Unity stores Texture2D rows bottom-to-top; flip vertically for standard top-down PNG
                            TextureOperations.FlipBGRA32Vertically(bgra, width, height);

                            string outPath = Path.Combine(cacheDir, outFileName);
                            SaveBgraPng(bgra, width, height, outPath);
                            if (!res.ExtractedStages.Contains(outFileName))
                                res.ExtractedStages.Add(outFileName);
                        }
                        catch
                        {
                            // Skip any mismatched asset safely
                        }
                    }
                }
                catch (Exception ex)
                {
                    res.Message += $"Error reading {assetsFileName}: {ex.Message} ";
                }
            }

            am.UnloadAll();
            res.Success = res.ExtractedStages.Count > 0;
            if (res.Success)
                res.Message = $"Extracted {res.ExtractedStages.Count} real in-game stage backgrounds directly from NoImNotAHuman_Data.";
            else if (string.IsNullOrEmpty(res.Message))
                res.Message = "No room stage textures were matched in NoImNotAHuman_Data.";

            return res;
        }

        private static void SaveBgraPng(byte[] bgra, int width, int height, string outPath)
        {
            using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, width, height);
            var bmpData = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = width * 4;
                if (bmpData.Stride == rowBytes)
                {
                    Marshal.Copy(bgra, 0, bmpData.Scan0, bgra.Length);
                }
                else
                {
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(bgra, y * rowBytes, IntPtr.Add(bmpData.Scan0, y * bmpData.Stride), rowBytes);
                }
            }
            finally
            {
                bmp.UnlockBits(bmpData);
            }
            bmp.Save(outPath, ImageFormat.Png);
        }
    }
}
