using System.Linq;
using UnityEditor;

// Models under Assets/ImperialRome/Characters/ import as Unity Humanoids (the hero uses Mixamo bone
// names, which the avatar auto-mapper recognises). Its baked takes (Hero_Idle / Hero_Walk / Hero_Run)
// are renamed to Idle / Walk / Run and set to loop.
public class CharacterImportSettings : AssetPostprocessor
{
    static bool IsCharacter(string p) => p.Replace("\\", "/").Contains("/ImperialRome/Characters/");

    public override uint GetVersion() => 2;

    void OnPreprocessModel()
    {
        if (!IsCharacter(assetPath)) return;
        var mi = (ModelImporter)assetImporter;
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.importAnimation = true;
    }

    void OnPreprocessTexture()
    {
        if (!IsCharacter(assetPath)) return;
        var ti = (TextureImporter)assetImporter;
        if (assetPath.Contains("Normal")) ti.textureType = TextureImporterType.NormalMap;
        if (assetPath.Contains("MetallicRoughness")) ti.sRGBTexture = false;
        ti.maxTextureSize = 4096;
    }

    void OnPreprocessAnimation()
    {
        if (!IsCharacter(assetPath)) return;
        var mi = (ModelImporter)assetImporter;
        var clips = mi.defaultClipAnimations;
        if (clips == null || clips.Length == 0) return;
        foreach (var c in clips)
        {
            string n = c.takeName;
            int bar = n.LastIndexOf('|');
            if (bar >= 0) n = n.Substring(bar + 1);
            if (n.StartsWith("Hero_")) n = n.Substring(5);
            c.name = n;
            c.loopTime = true;
            c.loopPose = true;
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = true;
            c.keepOriginalPositionXZ = true;
        }
        mi.clipAnimations = clips.Where(c => !c.name.StartsWith("__")).ToArray();
    }
}
