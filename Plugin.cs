using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ClayTextures
{
    /// <summary>Shrinks the gorilla fur and tag textures into big flat blocks. Only you see it.</summary>
    [BepInPlugin("cole.claytextures", "Clay Textures", "1.3.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<int> FurResolution, GlowResolution;

        private void Awake()
        {
            Log = Logger;
            var range = new AcceptableValueRange<int>(4, 256);
            FurResolution = Config.Bind("Textures", "FurResolution", 32, new ConfigDescription(
                "Size in pixels of the gorilla's fur texture (the game uses 512). Lower is blockier. Use 4, 8, 16, 32, 64, 128 or 256. Restart to apply.", range));
            GlowResolution = Config.Bind("Textures", "GlowResolution", 16, new ConfigDescription(
                "Size in pixels of glowing textures such as lava (the game uses 128). It repeats 3 times across the body, so it needs a lower number than the fur. Restart to apply.", range));

            new Harmony(Info.Metadata.GUID).PatchAll(typeof(BodyPatch));
        }
    }

    /// <summary>Every place where the game puts a material on a gorilla's body.</summary>
    [HarmonyPatch]
    internal static class BodyPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(GorillaBodyRenderer), "Setup");
            yield return AccessTools.Method(typeof(GorillaBodyRenderer), "SetBodyType");
            yield return AccessTools.Method(typeof(GorillaBodyRenderer), nameof(GorillaBodyRenderer.SetMaterialIndex));
            yield return AccessTools.Method(typeof(GorillaBodyRenderer), nameof(GorillaBodyRenderer.SetSkinMaterials));
        }

        private static void Postfix(GorillaBodyRenderer __instance)
        {
            Clay.Apply(__instance.myDefaultSkinMaterialInstance);

            if (__instance.bodyType == GorillaBodyType.Skeleton) return;
            SkinnedMeshRenderer body = __instance.ActiveBody;
            if (body != null) Clay.Apply(body.sharedMaterial); // slot 0 is the fur; the chest is slot 1
        }
    }

    internal static class Clay
    {
        /// <summary>
        /// A texture slot of the game's UberShader. The texture is either a normal one or a slice of
        /// a shared texture array, and the shader variant decides which, so each is replaced in kind.
        /// </summary>
        private sealed class Slot
        {
            public readonly int Map, Atlas, Slice, SliceSource;
            public readonly ConfigEntry<int> Resolution;

            public Slot(string name, ConfigEntry<int> resolution)
            {
                Map = Shader.PropertyToID(name);
                Atlas = Shader.PropertyToID(name + "_Atlas");
                Slice = Shader.PropertyToID(name + "_AtlasSlice");
                SliceSource = Shader.PropertyToID(name + "_AtlasSliceSource");
                Resolution = resolution;
            }
        }

        private static readonly Slot[] Slots =
        {
            new Slot("_BaseMap", Plugin.FurResolution),
            new Slot("_EmissionMap", Plugin.GlowResolution),
        };

        // Rigs share textures, so each one is only shrunk once.
        private static readonly Dictionary<(Texture, int slice, int size), Texture> cache =
            new Dictionary<(Texture, int slice, int size), Texture>();
        private static readonly HashSet<Texture> made = new HashSet<Texture>();

        public static void Apply(Material material)
        {
            if (material == null) return;

            foreach (Slot slot in Slots)
            {
                int size = slot.Resolution.Value;

                if (material.HasProperty(slot.Map)
                    && material.GetTexture(slot.Map) is Texture2D map
                    && Shrink(map, 0, size) is Texture smallMap)
                {
                    material.SetTexture(slot.Map, smallMap);
                }

                // A slice source other than 0 means the mesh picks the slice, not the material.
                if (material.HasProperty(slot.Atlas) && material.HasProperty(slot.Slice)
                    && (!material.HasProperty(slot.SliceSource) || material.GetFloat(slot.SliceSource) == 0f)
                    && material.GetTexture(slot.Atlas) is Texture2DArray atlas
                    && Shrink(atlas, Mathf.RoundToInt(material.GetFloat(slot.Slice)), size) is Texture smallAtlas)
                {
                    material.SetTexture(slot.Atlas, smallAtlas);
                    material.SetFloat(slot.Slice, 0f);
                }
            }

            FreezeLava(material);
        }

        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        private static readonly int ScrollSpeed = Shader.PropertyToID("_EmissionUVScrollSpeed");
        private static readonly int WaveAmplitude = Shader.PropertyToID("_WaveAmplitude");
        private static readonly int GlowSine = Shader.PropertyToID("_InnerGlowSine");

        /// <summary>Stops the lava from drifting, wobbling and pulsing.</summary>
        private static void FreezeLava(Material material)
        {
            if (!material.HasProperty(EmissionMap)) return;
            Texture map = material.GetTexture(EmissionMap);
            if (map == null || map.name.IndexOf("lava", StringComparison.OrdinalIgnoreCase) < 0) return;

            if (material.HasProperty(ScrollSpeed))
            {
                Vector4 scroll = material.GetVector(ScrollSpeed);
                scroll.x = scroll.y = 0f; // z is the texture's scale, not a speed
                material.SetVector(ScrollSpeed, scroll);
            }
            if (material.HasProperty(WaveAmplitude)) material.SetFloat(WaveAmplitude, 0f);
            if (material.HasProperty(GlowSine)) material.SetFloat(GlowSine, 0f);
        }

        /// <summary>
        /// Returns a small copy of the texture, or null if there is nothing to do. The game's textures
        /// already contain smaller versions of themselves (mips), so this copies one on the GPU.
        /// </summary>
        private static Texture Shrink(Texture source, int slice, int size)
        {
            if (source == null || made.Contains(source)) return null;
            if (cache.TryGetValue((source, slice, size), out Texture small)) return small;

            int mip = 0;
            while (Mathf.Max(source.width, source.height) >> mip > size) mip++;

            if (mip > 0 && mip < source.mipmapCount)
            {
                int width = Mathf.Max(1, source.width >> mip);
                int height = Mathf.Max(1, source.height >> mip);

                if (source is Texture2DArray)
                {
                    var array = new Texture2DArray(width, height, 1, source.graphicsFormat, TextureCreationFlags.None);
                    array.Apply(false, true);
                    small = array;
                }
                else
                {
                    var texture = new Texture2D(width, height, source.graphicsFormat, TextureCreationFlags.None);
                    texture.Apply(false, true);
                    small = texture;
                }

                small.name = source.name + " (clay)";
                small.filterMode = FilterMode.Point;
                small.wrapModeU = source.wrapModeU;
                small.wrapModeV = source.wrapModeV;
                Graphics.CopyTexture(source, slice, mip, small, 0, 0);

                made.Add(small);
                Plugin.Log.LogInfo($"{source.name} [{slice}]: {source.width}x{source.height} -> {width}x{height}");
            }

            cache[(source, slice, size)] = small;
            return small;
        }
    }
}
