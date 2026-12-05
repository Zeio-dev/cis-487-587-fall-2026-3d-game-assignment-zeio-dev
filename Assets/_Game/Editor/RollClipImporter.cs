using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the player's Maya-made animations in Assets/_Game/Player/Animations (e.g. Hero@Roll.fbx):
/// Humanoid, using the Human Basic Motions mannequin's avatar (same skeleton), no looping, and the root motion
/// baked into the pose (the dodge itself moves the player; the clip only animates the body).
/// Runs automatically whenever such a file is imported (right-click > Reimport to re-apply).
/// </summary>
public class RollClipImporter : AssetPostprocessor
{
    const string Folder = "Assets/_Game/Player/Animations/";
    const string AvatarSource = "Assets/Kevin Iglesias/Human Animations/Models/HumanM_Model.fbx";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Folder) || !assetPath.EndsWith(".fbx")) return;
        var importer = (ModelImporter)assetImporter;
        importer.importAnimation = true;
        importer.animationType = ModelImporterAnimationType.Human;

        Avatar avatar = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AvatarSource))
            if (o is Avatar a) { avatar = a; break; }
        if (avatar)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
        }
        else
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            Debug.LogWarning("[Roll Clip Importer] Couldn't find the mannequin's avatar at " + AvatarSource + "; making one from the clip.");
        }
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(Folder) || !assetPath.EndsWith(".fbx")) return;
        var importer = (ModelImporter)assetImporter;
        var clips = importer.defaultClipAnimations;
        if (clips == null || clips.Length == 0) return;
        foreach (var c in clips)
        {
            c.loopTime = false;
            c.lockRootRotation = true;          // bake the body's turn into the pose (the roll stays visible)
            c.keepOriginalOrientation = true;
            c.lockRootHeightY = true;           // the dip / roll height stays in the pose
            c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true;        // stays in place: the dodge moves the player
            c.keepOriginalPositionXZ = true;
            if (assetPath.Contains("@Roll")) c.name = "Roll";
            if (assetPath.Contains("@Kneel")) c.name = "Kneel";
        }
        importer.clipAnimations = clips;
    }
}
