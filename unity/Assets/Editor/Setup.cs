using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

// Makes everything in the project that isn't code: graphics settings, stone, the one scene. Run it from the menu
// (Ashen Depths > Set up) after `npm run unity:assets`, or let the GitHub build call Setup.Android.
public static class Setup {
  const string Res = "Assets/Resources/", Scene = "Assets/Main.unity";

  [MenuItem("Ashen Depths/Set up")]
  public static void Prepare() {
    if (!Directory.Exists(Res + "web")) throw new Exception("No art yet. Run `npm run unity:assets` in the repo first.");
    Graphics(); Textures(); Stone(); Fonts(); Models();
    var panel = Asset<PanelSettings>(Res + "Panel.asset"); panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Res + "ui.tss"); panel.scaleMode = PanelScaleMode.ScaleWithScreenSize; panel.referenceResolution = new Vector2Int(1280, 720); panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight; panel.match = 1; EditorUtility.SetDirty(panel);
    var old = AssetDatabase.FindAssets("t:AnimationClip", new[] { Res + "web" }).SelectMany(g => AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(g))).OfType<AnimationClip>().FirstOrDefault(c => c.legacy);
    if (old) throw new Exception($"{old.name} was imported as a Legacy clip; the game needs Mecanim clips. Check the glTF import settings.");
    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); var cam = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>(); cam.gameObject.AddComponent<AudioListener>(); cam.fieldOfView = 48; cam.nearClipPlane = 1; cam.farClipPlane = 60; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.016f, .012f, .014f); cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
    RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; var volume = new GameObject("Look").AddComponent<Volume>(); volume.isGlobal = true; volume.sharedProfile = Look(); EditorSceneManager.SaveScene(scene, Scene); EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
    Models(); // again: what came before can make Unity import them once more, and some then lose their pictures
  }
  static T Asset<T>(string path) where T : ScriptableObject { var a = AssetDatabase.LoadAssetAtPath<T>(path); if (!a) AssetDatabase.CreateAsset(a = ScriptableObject.CreateInstance<T>(), path); return a; }

  static void Graphics() {
    Directory.CreateDirectory("Assets/Settings"); var renderer = Asset<UniversalRendererData>("Assets/Settings/Renderer.asset"); var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Pipeline.asset");
    if (!rp) AssetDatabase.CreateAsset(rp = UniversalRenderPipelineAsset.Create(renderer), "Assets/Settings/Pipeline.asset");
    renderer.renderingMode = RenderingMode.ForwardPlus; EditorUtility.SetDirty(renderer); // the whole floor is one mesh, and plain Forward allows only 8 lamps on a mesh
    rp.maxAdditionalLightsCount = 8; rp.supportsHDR = true; rp.msaaSampleCount = 2; rp.renderScale = 0.9f; rp.shadowDistance = 34; rp.shadowCascadeCount = 1; rp.mainLightShadowmapResolution = 2048; EditorUtility.SetDirty(rp); GraphicsSettings.defaultRenderPipeline = rp; QualitySettings.renderPipeline = rp; PlayerSettings.colorSpace = ColorSpace.Linear;
  }
  static VolumeProfile Look() {
    const string path = "Assets/Settings/Look.asset"; AssetDatabase.DeleteAsset(path); var p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path);
    var bloom = p.Add<Bloom>(true); bloom.intensity.value = 1; bloom.threshold.value = 0.95f; bloom.scatter.value = 0.72f; var tone = p.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.Neutral; var edge = p.Add<Vignette>(true); edge.intensity.value = 0.46f; var grade = p.Add<ColorAdjustments>(true); grade.postExposure.value = 0.05f; grade.contrast.value = 18; grade.saturation.value = 10;
    var split = p.Add<SplitToning>(true); split.shadows.value = new Color(.46f, .48f, .54f); split.highlights.value = new Color(.55f, .5f, .44f); // cold in the dark, warm by the fire
    foreach (var c in p.components) AssetDatabase.AddObjectToAsset(c, p); return p;
  }
  // Models imported before the pipeline was set have materials it can't draw: they'd be invisible. glTFast also remembers
  // the first pipeline it saw, so importing them again isn't enough until it forgets.
  static void Models() {
    AssetDatabase.SaveAssets(); string[] Blank() => Directory.GetFiles(Res + "web", "*.gltf", SearchOption.AllDirectories).Where(f => { var all = AssetDatabase.LoadAllAssetsAtPath(f).OfType<Material>().ToArray(); return !all.All(m => AssetDatabase.GetAssetPath(m.shader).EndsWith(".shadergraph")) || !all.Any(m => m.GetTexture("baseColorTexture") is { } t && AssetDatabase.GetAssetPath(t).Contains("/pictures/")); }).ToArray();
    var blank = Blank(); if (blank.Length == 0) return;
    foreach (var type in new[] { "RenderPipelineUtils", "Materials.MaterialGenerator" }) Type.GetType($"GLTFast.{type}, glTFast", true).GetMethod("ResetStaticsOnLoad", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
    foreach (var f in blank) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate);
    blank = Blank(); if (blank.Length > 0) throw new Exception($"{blank.Length} models would be invisible or have no compressed pictures, such as {blank[0]}.");
  }
  // The style sheet needs finished font assets. Given a plain font file, Unity makes one on first use, but not while it prepares
  // text in the background, and a screen full of text (the title) then stays blank.
  static void Fonts() {
    foreach (var name in new[] { "Cinzel-Bold", "Inter-Medium" }) {
      string path = $"{Res}fonts/{name} SDF.asset"; if (AssetDatabase.LoadAssetAtPath<FontAsset>(path)) continue;
      var f = FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>($"{Res}fonts/{name}.ttf")); AssetDatabase.CreateAsset(f, path); f.material.name = name + " material"; f.atlasTexture.name = name + " atlas"; AssetDatabase.AddObjectToAsset(f.material, f); AssetDatabase.AddObjectToAsset(f.atlasTexture, f); EditorUtility.SetDirty(f);
    }
    AssetDatabase.SaveAssets(); AssetDatabase.ImportAsset(Res + "style.uss", ImportAssetOptions.ForceUpdate); // it was read before they were there
  }
  static void Textures() {
    foreach (var file in new[] { "floor", "wall", "cap", "moss", "moss2", "hang", "ivy" }) if (AssetImporter.GetAtPath($"{Res}web/textures/{file}_n.png") is TextureImporter n && n.textureType != TextureImporterType.NormalMap) { n.textureType = TextureImporterType.NormalMap; n.SaveAndReimport(); }
  }
  static void Stone() {
    Directory.CreateDirectory(Res + "Stone");
    foreach (var name in new[] { "floor", "wall", "cap", "rock", "moss", "moss2", "hang", "ivy" }) {
      string from = name == "rock" ? "wall" : name;
      string path = $"{Res}Stone/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (!m) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Universal Render Pipeline/Lit")), path);
      m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Res}web/textures/{from}.png")); m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Res}web/textures/{from}_n.png")); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_Smoothness", 0.12f);
      if (name is "moss" or "moss2" or "hang" or "ivy") { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", name == "ivy" ? 0.5f : 0.4f); m.EnableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450; } EditorUtility.SetDirty(m);
    }
  }

  // Called by .github/workflows/unity.yml.
  public static void Android() {
    Prepare(); string Env(string k) => Environment.GetEnvironmentVariable(k); var phone = NamedBuildTarget.Android; int.TryParse(Env("BUILD_NUMBER"), out int number);
    PlayerSettings.productName = "Ashen Depths (Unity)"; PlayerSettings.companyName = "jayyjayyyy"; PlayerSettings.SetApplicationIdentifier(phone, "com.jayyjayyyy.ashendepths.unity"); // its own id, so it sits beside the web version instead of replacing it
    PlayerSettings.bundleVersion = $"0.3.{number}"; PlayerSettings.Android.bundleVersionCode = Math.Max(1, number); PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation; PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false; PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
    PlayerSettings.SetScriptingBackend(phone, ScriptingImplementation.IL2CPP); PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; PlayerSettings.SetManagedStrippingLevel(phone, ManagedStrippingLevel.Low); EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
    if (AssetDatabase.LoadAssetAtPath<Texture2D>(Res + "web/icon.png") is { } icon) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
    bool mine = !string.IsNullOrEmpty(Env("ASHEN_KEYSTORE_FILE")); PlayerSettings.Android.useCustomKeystore = true; PlayerSettings.Android.keystoreName = mine ? Env("ASHEN_KEYSTORE_FILE") : Path.GetFullPath("../android/app/ashen-debug.keystore");
    PlayerSettings.Android.keystorePass = mine ? Env("ASHEN_KEYSTORE_PASSWORD") : "android"; PlayerSettings.Android.keyaliasName = mine ? Env("ASHEN_KEY_ALIAS") : "androiddebugkey"; PlayerSettings.Android.keyaliasPass = mine ? string.IsNullOrEmpty(Env("ASHEN_KEY_PASSWORD")) ? Env("ASHEN_KEYSTORE_PASSWORD") : Env("ASHEN_KEY_PASSWORD") : "android";
    var done = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, locationPathName = "Build/AshenDepthsUnity.apk", options = BuildOptions.CompressWithLz4HC });
    if (done.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception($"Build failed with {done.summary.totalErrors} errors");
  }
}

// Roughness and normal maps hold numbers, not colors. Half size is enough for both: nobody is more than a few hundred pixels tall.
class Pictures : AssetPostprocessor {
  void OnPreprocessTexture() {
    if (!assetPath.Contains("/pictures/") || !assetPath.Contains("_data.")) return;
    var t = (TextureImporter)assetImporter; t.sRGBTexture = false; t.maxTextureSize = 512;
  }
  // Music stays compressed and is unpacked as it plays, so a fight doesn't start with a pause.
  void OnPreprocessAudio() {
    if (!assetPath.Contains("/music/")) return;
    var a = (AudioImporter)assetImporter; var how = a.defaultSampleSettings; how.loadType = AudioClipLoadType.CompressedInMemory; a.defaultSampleSettings = how;
  }
}
