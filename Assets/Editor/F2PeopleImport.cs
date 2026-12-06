// F2PeopleImport.cs — import settings for the People2 detail normal maps (Assets/Resources/People2/*_nrm.png, written by
// Tools/People2/build.py: the hero driver's suit folds, seams and stitching for People2Hero.shader). The project has no
// .meta files in git, so the build's import decides: linear data (sRGB off: rg = tangent-space normal xy, b = cavity,
// read raw by the shader, not as a Unity "normal map" type), mips, trilinear, clamp, up to 2048 (half the atlas: memory; the folds stay soft anyway); Android ASTC 5x5 (normals band
// at 6x6), WebGL the project default. people2_atlas (the drivers' colour atlas, 4096 x 2048: the hero suit at 2048^2 and
// its sharp logo / text page) was imported with Unity's defaults: cut to 2048 x 1024 (half the detail) and ASTC 6x6 (text
// edges smeared): now kept at 4096, ASTC 6x6 at full size (sharper than 4x4 at half; 4.7 MB with mips), trilinear with aniso 4 (logos on a turned body), alpha (tint) as is.
// people4_atlas (the pit crew's, the same layout; only in the story films, never close up as the menu driver): the same
// settings at half size (2048 x 1024: memory). people2_dec (the hero's logos and suit text: the atlas' decal page drawn
// 2x finer and filtered down to 1024^2, People2Hero reads it for that page): ASTC 4x4 on Android (small letters keep their
// edges; 6x6 smeared a letter into one or two blocks at the menu's distance; 1.4 MB with mips), Kaiser mips (sharper than
// box) for it and both atlases, trilinear, aniso 4. Only *_nrm, people2_atlas, people4_atlas, people2_dec and people2_helm under
// Resources/People2 are touched.
using UnityEditor;
using UnityEngine;

public class F2PeopleImport : AssetPostprocessor
{
    public const string Folder = "Assets/Resources/People2/";

    public override uint GetVersion() => 9;

    void OnPreprocessTexture()
    {
        string p = assetPath.Replace('\\', '/');
        if (!p.StartsWith(Folder)) return;
        string n = System.IO.Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
        if (n == "people2_atlas") { Atlas((TextureImporter)assetImporter, 4096); return; }
        if (n == "people4_atlas") { Atlas((TextureImporter)assetImporter, 2048); return; }
        if (n == "people2_dec") { Atlas((TextureImporter)assetImporter, 1024, TextureImporterFormat.ASTC_4x4); return; }
        if (n == "people2_helm") { Helm((TextureImporter)assetImporter); return; }
        if (!n.EndsWith("_nrm")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.textureShape = TextureImporterShape.Texture2D;
        ti.sRGBTexture = false;
        ti.isReadable = false;
        ti.alphaSource = TextureImporterAlphaSource.None;
        ti.mipmapEnabled = true;
        ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
        ti.streamingMipmaps = false;
        ti.npotScale = TextureImporterNPOTScale.ToNearest;
        ti.maxTextureSize = 4096;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 1;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Android", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.ASTC_6x6, textureCompression = TextureImporterCompression.CompressedHQ,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "WebGL", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.Automatic, textureCompression = TextureImporterCompression.Compressed,
            compressionQuality = 50, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
    }

    // people2_helm: the helmet design cells (Tools/People2/helmets.py): 4 x 4 cells of 768 (3072^2), R / G / B = the accents' weights,
    // A = ink (white / black, any opacity); linear data, mips, clamp, read only by helmet pixels (People2Helm.cginc). Both platforms
    // use 2048^2 (cells of 512; the 3072^2 source is scaled down): a power of two, so it really compresses (the first test build kept
    // the NPOT 3072 file uncompressed on Android: 48 MB). Android ASTC 6x6 (~2.4 MB with mips), WebGL DXT5 (~5 MB with mips)
    static void Helm(TextureImporter ti)
    {
        ti.textureType = TextureImporterType.Default;
        ti.textureShape = TextureImporterShape.Texture2D;
        ti.sRGBTexture = false;
        ti.isReadable = false;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.mipmapEnabled = true;
        ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
        ti.streamingMipmaps = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.maxTextureSize = 4096;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 1;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Android", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.ASTC_6x6, textureCompression = TextureImporterCompression.CompressedHQ,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "WebGL", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.Automatic, textureCompression = TextureImporterCompression.Compressed,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
    }

    static void Atlas(TextureImporter ti, int size, TextureImporterFormat android = TextureImporterFormat.ASTC_6x6)
    {
        ti.textureType = TextureImporterType.Default;
        ti.textureShape = TextureImporterShape.Texture2D;
        ti.sRGBTexture = true;
        ti.isReadable = false;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.mipmapEnabled = true;
        ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
        ti.streamingMipmaps = false;
        ti.npotScale = TextureImporterNPOTScale.ToNearest;
        ti.maxTextureSize = size;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 4;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Android", overridden = true, maxTextureSize = size,
            format = android, textureCompression = TextureImporterCompression.CompressedHQ,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "WebGL", overridden = true, maxTextureSize = size,
            format = TextureImporterFormat.Automatic, textureCompression = TextureImporterCompression.CompressedHQ,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
    }
}
