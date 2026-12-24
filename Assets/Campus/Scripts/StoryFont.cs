using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

namespace HasuCampus
{
    /// <summary>
    /// The story's message window font, Klee One SemiBold from the game's APK (src/characters/storyLine.ts), loaded at run
    /// time and never part of the project: the store's woff2 cut (public/assets/story/novel/) as a TTF, made by
    /// tools/make_ui_assets.py in Local/fonts/ (Unity's FreeType can't open woff2: "Unable to load font face", 2026-12-22),
    /// else a Japanese system font. Loaded as a UI Toolkit dynamic SDF FontAsset (Load) for the rest of the HUD, and as a
    /// TextMeshPro dynamic SDF TMP_FontAsset (CreateTmp) with the game's StoryUIWindow outline material for the message
    /// window (#16).
    /// </summary>
    public static class StoryFont
    {
        const string Message = "KleeOne-SemiBold-message", Novel = "KleeOne-SemiBold-novel";
        /// <summary>UI Toolkit atlas: sampled at 56 pt with 6 px of padding on 4096² pages (~3,600 glyphs a page).</summary>
        const int Size = 56, Padding = 6, Atlas = 4096;
        /// <summary>
        /// TMP atlas: 64 pt with 8 px of padding keeps the exact 1:8 ratio of the game's 32 pt / 4 px KleeOne-SemiBold SDF
        /// atlas, so UpdateShaderRatios puts _FaceDilate 0.2 + _OutlineWidth 0.2 at 0.05 em outside the glyph
        /// (src/characters/storyLine.ts).
        /// </summary>
        const int TmpSize = 64, TmpPadding = 8, TmpAtlas = 2048, UiTmpAtlas = 1024;
        const string MobileSdfShader = "TextMeshPro/Mobile/Distance Field";

        static readonly string[] JapaneseOsFonts =
        {
            "ヒラギノ角ゴシック W6", "Hiragino Sans", "ヒラギノ角ゴ", "Hiragino Kaku Gothic",
            "NotoSansJP", "NotoSansCJK", "YuGothic", "Meiryo", "Arial Unicode",
        };
        static readonly string[] UiOsFonts =
        {
            "HelveticaNeue", "Helvetica", "SFNS", "Arial", "NotoSans", "DejaVuSans", "LiberationSans",
        };

        static FontAsset font;
        /// <summary>Where the font came from (a path, or the system font's name).</summary>
        public static string Source { get; private set; }
        /// <summary>Where the TextMeshPro story font came from (a path, or the system font's name).</summary>
        public static string TmpSource { get; private set; }

        /// <summary>
        /// Whether TMP Essential Resources are imported (TMP Settings and the Mobile SDF shader); checked via
        /// Resources.Load so missing resources don't pop the editor importer window or throw in batch mode.
        /// </summary>
        public static bool TmpEssentialsReady =>
            Resources.Load<TMP_Settings>("TMP Settings") != null && Shader.Find(MobileSdfShader) != null;

        public static FontAsset Load()
        {
            if (font != null) return font;
            var local = LocalFontsDir;
            foreach (var path in new[] { Path.Combine(local, Message + ".ttf"), Path.Combine(local, Novel + ".ttf") })
            {
                if (!File.Exists(path)) continue;
                font = FontAsset.CreateFontAsset(path, 0, Size, Padding, GlyphRenderMode.SDFAA, Atlas, Atlas);
                if (font != null) { Source = path; break; }
                Debug.Log($"[campus] font: couldn't open {path}");
            }
            // (Hiragino on a Mac: storyLine.ts's fallback faces)
            foreach (var (family, style) in new[] { ("Hiragino Sans", "W6"), ("Hiragino Kaku Gothic ProN", "W6"), ("Hiragino Sans", "W3") })
            {
                if (font != null) break;
                font = FontAsset.CreateFontAsset(family, style, Size);
                if (font != null) Source = $"{family} {style} (system)";
            }
            if (font != null) font.name = Path.GetFileNameWithoutExtension(Source);
            Debug.Log($"[campus] font: {Source ?? "none"}");
            return font;
        }

        /// <summary>
        /// Create a dynamic TMP_FontAsset for Klee One SemiBold (or a Japanese OS fallback) configured with the game's
        /// StoryUIWindow SDF outline material (KleeOne-SemiBold SDF_ADV). Caller owns the returned asset and ownedSource
        /// and frees both with DestroyTmp.
        /// </summary>
        public static TMP_FontAsset CreateTmp(out Font ownedSource)
        {
            ownedSource = null;
            if (Shader.Find(MobileSdfShader) == null)
            {
                Debug.LogWarning("[campus] tmp font: TextMeshPro/Mobile/Distance Field shader not found; run Campus ▸ Import TMP Essentials");
                return null;
            }
            TMP_FontAsset asset = null;
            string source = null;
            var local = LocalFontsDir;
            foreach (var path in new[] { Path.Combine(local, Message + ".ttf"), Path.Combine(local, Novel + ".ttf") })
            {
                if (!File.Exists(path)) continue;
                asset = TryCreateTmpFromFile(path, TmpAtlas, out ownedSource);
                if (asset != null) { source = path; break; }
                Debug.Log($"[campus] tmp font: couldn't open {path}");
            }
            if (asset == null)
                asset = TryCreateTmpFromOs(JapaneseOsFonts, TmpAtlas, out ownedSource, out source);
            if (asset != null)
            {
                asset.name = Path.GetFileNameWithoutExtension(source) + " SDF";
                ApplyOutline(asset.material);
                TmpSource = source;
                if (Source == null) Source = source;
            }
            Debug.Log($"[campus] tmp font: {source ?? "none"}");
            return asset;
        }

        /// <summary>
        /// Create a dynamic TMP_FontAsset for UI / English text on the message canvas (un-outlined base material, same
        /// 1:8 SDF padding ratio so a cloned material with ApplyOutline matches the game's 0.05 em outline).
        /// </summary>
        public static TMP_FontAsset CreateUiTmp(out Font ownedSource)
        {
            ownedSource = null;
            if (Shader.Find(MobileSdfShader) == null) return null;
            var asset = TryCreateTmpFromOs(UiOsFonts, UiTmpAtlas, out ownedSource, out var source);
            if (asset == null)
            {
                var local = LocalFontsDir;
                foreach (var path in new[] { Path.Combine(local, Message + ".ttf"), Path.Combine(local, Novel + ".ttf") })
                {
                    if (!File.Exists(path)) continue;
                    asset = TryCreateTmpFromFile(path, UiTmpAtlas, out ownedSource);
                    if (asset != null) { source = path; break; }
                }
            }
            if (asset == null)
            {
                var builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (builtin != null)
                {
                    asset = TMP_FontAsset.CreateFontAsset(builtin, TmpSize, TmpPadding, GlyphRenderMode.SDFAA, UiTmpAtlas, UiTmpAtlas, TMPro.AtlasPopulationMode.Dynamic, true);
                    if (asset != null) source = "LegacyRuntime.ttf";
                }
            }
            if (asset != null) asset.name = Path.GetFileNameWithoutExtension(source ?? "UI") + " SDF";
            return asset;
        }

        /// <summary>
        /// The game's StoryUIWindow SDF outline (KleeOne-SemiBold SDF_ADV, src/characters/storyLine.ts): white face,
        /// black outline, no underlay; face dilate 0.2 and outline 0.2 cancel on the inside so the white glyph keeps its
        /// true weight and the black outline sits 0.05 em outside (with the 1:8 padding-to-size ratio).
        /// </summary>
        public static void ApplyOutline(Material mat)
        {
            if (mat == null) return;
            ShaderUtilities.GetShaderPropertyIDs();
            mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
            mat.DisableKeyword(ShaderUtilities.Keyword_Underlay);
            mat.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.2f);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
            mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0f);
            ShaderUtilities.UpdateShaderRatios(mat);
        }

        /// <summary>Free a runtime TMP_FontAsset along with its atlas textures, material and owned source Font.</summary>
        public static void DestroyTmp(TMP_FontAsset asset, Font ownedSource)
        {
            if (asset != null)
            {
                if (asset.atlasTextures != null)
                {
                    foreach (var t in asset.atlasTextures)
                        if (t != null) UnityEngine.Object.Destroy(t);
                }
                if (asset.material != null) UnityEngine.Object.Destroy(asset.material);
                UnityEngine.Object.Destroy(asset);
            }
            if (ownedSource != null) UnityEngine.Object.Destroy(ownedSource);
        }

        static string LocalFontsDir => Path.Combine(Application.dataPath, "..", "Local", "fonts");

        static TMP_FontAsset TryCreateTmpFromFile(string path, int atlas, out Font ownedSource)
        {
            ownedSource = null;
            // TMP 3.0.7 (Unity 2022.3) only exposes CreateFontAsset(Font, ...), not CreateFontAsset(string, ...);
            // Unity's new Font(path) constructor loads an external TTF/TTC file into a Font usable by FontEngine.
            var src = new Font(path);
            var asset = TMP_FontAsset.CreateFontAsset(src, TmpSize, TmpPadding, GlyphRenderMode.SDFAA, atlas, atlas, TMPro.AtlasPopulationMode.Dynamic, true);
            if (asset == null)
            {
                UnityEngine.Object.Destroy(src);
                return null;
            }
            ownedSource = src;
            return asset;
        }

        static TMP_FontAsset TryCreateTmpFromOs(string[] preferred, int atlas, out Font ownedSource, out string source)
        {
            ownedSource = null;
            source = null;
            var paths = Font.GetPathsToOSFonts();
            if (paths == null || paths.Length == 0) return null;
            foreach (var needle in preferred)
            {
                foreach (var path in paths)
                {
                    if (path.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var asset = TryCreateTmpFromFile(path, atlas, out ownedSource);
                    if (asset != null)
                    {
                        source = $"{Path.GetFileNameWithoutExtension(path)} (system)";
                        return asset;
                    }
                }
            }
            return null;
        }
    }
}
