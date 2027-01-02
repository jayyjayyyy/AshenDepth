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
using UnityEngine.UIElements;

// Makes everything in the project that isn't code: graphics settings, stone, the one scene. Run it from the menu
// (Ashen Depths > Set up) after `npm run unity:assets`, or let the GitHub build call Setup.Android.
public static class Setup {
  const string Res = "Assets/Resources/", Scene = "Assets/Main.unity";

  [MenuItem("Ashen Depths/Set up")]
  public static void Prepare() {
    if (!Directory.Exists(Res + "web")) throw new Exception("No art yet. Run `npm run unity:assets` in the repo first.");
    Graphics(); Textures(); Stone(); Models();
    var panel = Asset<PanelSettings>(Res + "Panel.asset"); panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Res + "ui.tss"); panel.scaleMode = PanelScaleMode.ScaleWithScreenSize; panel.referenceResolution = new Vector2Int(1280, 720); panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight; panel.match = 1; EditorUtility.SetDirty(panel);
    var old = AssetDatabase.FindAssets("t:AnimationClip", new[] { Res + "web" }).SelectMany(g => AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(g))).OfType<AnimationClip>().FirstOrDefault(c => c.legacy);
    if (old) throw new Exception($"{old.name} was imported as a Legacy clip; the game needs Mecanim clips. Check the glTF import settings.");
    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); var cam = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>(); cam.gameObject.AddComponent<AudioListener>(); cam.fieldOfView = 48; cam.nearClipPlane = 1; cam.farClipPlane = 60; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.016f, .012f, .014f); cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
    var volume = new GameObject("Look").AddComponent<Volume>(); volume.isGlobal = true; volume.sharedProfile = Look(); EditorSceneManager.SaveScene(scene, Scene); EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
    AssetDatabase.SaveAssets(); Pictures();
  }
  // Last of all, because saving can make Unity import the models once more, and some then lose the files in web/pictures
  // or hold uncompressed copies of their own. Importing those again puts it right.
  static void Pictures() {
    string Wrong(string f) => AssetDatabase.LoadAllAssetsAtPath(f).OfType<Texture2D>().Any() ? "holds its own pictures" : !AssetDatabase.GetDependencies(f).Any(d => d.Contains("/pictures/")) ? "has lost its pictures" : null;
    string[] Bad() => Directory.GetFiles(Res + "web", "*.gltf", SearchOption.AllDirectories).Where(f => Wrong(f) != null).ToArray();
    var bad = Bad(); if (bad.Length == 0) return; Debug.Log($"Importing {bad.Length} models again: {bad[0]} {Wrong(bad[0])}.");
    foreach (var f in bad) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate);
    bad = Bad(); if (bad.Length > 0) throw new Exception($"{bad.Length} models aren't using the compressed files in web/pictures: {bad[0]} {Wrong(bad[0])}.");
  }
  static T Asset<T>(string path) where T : ScriptableObject { var a = AssetDatabase.LoadAssetAtPath<T>(path); if (!a) AssetDatabase.CreateAsset(a = ScriptableObject.CreateInstance<T>(), path); return a; }

  static void Graphics() {
    Directory.CreateDirectory("Assets/Settings"); var renderer = Asset<UniversalRendererData>("Assets/Settings/Renderer.asset"); var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Pipeline.asset");
    if (!rp) AssetDatabase.CreateAsset(rp = UniversalRenderPipelineAsset.Create(renderer), "Assets/Settings/Pipeline.asset");
    renderer.renderingMode = RenderingMode.ForwardPlus; EditorUtility.SetDirty(renderer); // the whole floor is one mesh, and plain Forward allows only 8 lamps on a mesh
    rp.maxAdditionalLightsCount = 8; rp.supportsHDR = true; rp.msaaSampleCount = 2; rp.renderScale = 0.9f; EditorUtility.SetDirty(rp); GraphicsSettings.defaultRenderPipeline = rp; QualitySettings.renderPipeline = rp; PlayerSettings.colorSpace = ColorSpace.Linear;
  }
  static VolumeProfile Look() {
    const string path = "Assets/Settings/Look.asset"; AssetDatabase.DeleteAsset(path); var p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path);
    var bloom = p.Add<Bloom>(true); bloom.intensity.value = 0.7f; bloom.threshold.value = 1; var tone = p.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.Neutral; var edge = p.Add<Vignette>(true); edge.intensity.value = 0.32f; var grade = p.Add<ColorAdjustments>(true); grade.postExposure.value = 0.25f;
    foreach (var c in p.components) AssetDatabase.AddObjectToAsset(c, p); return p;
  }
  // Models imported before the pipeline was set have materials it can't draw: they'd be invisible. glTFast also remembers
  // the first pipeline it saw, so importing them again isn't enough until it forgets.
  static void Models() {
    AssetDatabase.SaveAssets(); string[] Blank() => Directory.GetFiles(Res + "web", "*.gltf", SearchOption.AllDirectories).Where(f => !AssetDatabase.LoadAllAssetsAtPath(f).OfType<Material>().All(m => AssetDatabase.GetAssetPath(m.shader).EndsWith(".shadergraph"))).ToArray();
    var blank = Blank(); if (blank.Length == 0) return;
    foreach (var type in new[] { "RenderPipelineUtils", "Materials.MaterialGenerator" }) Type.GetType($"GLTFast.{type}, glTFast", true).GetMethod("ResetStaticsOnLoad", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
    foreach (var f in blank) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate);
    blank = Blank(); if (blank.Length > 0) throw new Exception($"{blank.Length} models would be invisible, such as {blank[0]}.");
  }
  static void Textures() {
    foreach (var file in new[] { "floor", "wall", "cap" }) if (AssetImporter.GetAtPath($"{Res}web/textures/{file}_n.png") is TextureImporter n && n.textureType != TextureImporterType.NormalMap) { n.textureType = TextureImporterType.NormalMap; n.SaveAndReimport(); }
  }
  static void Stone() {
    Directory.CreateDirectory(Res + "Stone");
    foreach (var name in new[] { "floor", "wall", "cap" }) {
      string path = $"{Res}Stone/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (!m) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Universal Render Pipeline/Lit")), path);
      m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Res}web/textures/{name}.png")); m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Res}web/textures/{name}_n.png")); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_Smoothness", 0.12f); EditorUtility.SetDirty(m);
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
class Shrink : AssetPostprocessor {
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
