using UnityEditor;

/// <summary>
/// Any picture dropped into Assets/_Game/UI/Art/Skill Icons imports as a UI sprite (transparent, crisp, no mipmaps),
/// ready to drag onto a skill button's Custom Icon.
/// </summary>
public class SkillIconImporter : AssetPostprocessor
{
    const string Folder = "Assets/_Game/UI/Art/Skill Icons/";

    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(Folder)) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.maxTextureSize = 1024;
    }
}
