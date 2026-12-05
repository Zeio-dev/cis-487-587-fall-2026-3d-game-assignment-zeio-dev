using UnityEditor;

/// <summary>
/// Any picture dropped into Assets/_Game/Resources/Screens imports as a full-screen UI sprite
/// (sharp, uncompressed, up to 4K). Exit_Screen.png there is shown by the Exit Screen.
/// </summary>
public class ScreenImageImporter : AssetPostprocessor
{
    const string Folder = "Assets/_Game/Resources/Screens/";

    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(Folder)) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.maxTextureSize = 4096;
    }
}
