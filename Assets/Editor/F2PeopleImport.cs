// F2PeopleImport.cs — import settings for the People2 detail normal maps (Assets/Resources/People2/*_nrm.png, written by
// Tools/People2/build.py: the hero driver's suit folds, seams and stitching for People2Hero.shader). The project has no
// .meta files in git, so the build's import decides: linear data (sRGB off: rg = tangent-space normal xy, b = cavity,
// read raw by the shader, not as a Unity "normal map" type), mips, trilinear, clamp; Android ASTC 5x5 (normals band
// at 6x6), WebGL the project default. Only files named *_nrm under Resources/People2 are touched.
using UnityEditor;
using UnityEngine;

public class F2PeopleImport : AssetPostprocessor
{
    public const string Folder = "Assets/Resources/People2/";

    public override uint GetVersion() => 1;

    void OnPreprocessTexture()
    {
        string p = assetPath.Replace('\\', '/');
        if (!p.StartsWith(Folder)) return;
        string n = System.IO.Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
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
        ti.maxTextureSize = 2048;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 1;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Android", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.ASTC_5x5, textureCompression = TextureImporterCompression.CompressedHQ,
            compressionQuality = 100, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "WebGL", overridden = true, maxTextureSize = 2048,
            format = TextureImporterFormat.Automatic, textureCompression = TextureImporterCompression.Compressed,
            compressionQuality = 50, resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
        });
    }
}
