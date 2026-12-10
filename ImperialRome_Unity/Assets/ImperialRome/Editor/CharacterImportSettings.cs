using UnityEditor;

// Any model dropped under Assets/ImperialRome/Characters/ imports as a Unity Humanoid
// (the hero uses Mixamo bone names, which Unity's avatar auto-mapper recognises).
public class CharacterImportSettings : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.Replace('\', '/').Contains("/ImperialRome/Characters/")) return;
        var mi = (ModelImporter)assetImporter;
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.globalScale = 1f;
        mi.useFileScale = true;
    }
}
