// Stand-ins for the few things Setup.cs uses from the render pipeline package, which has no DLL to compile against. Only for the compile check.
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine.Rendering {
  public class VolumeParameter<T> { public T value; }
  public class VolumeComponent : ScriptableObject { }
  public class VolumeProfile : ScriptableObject { public List<VolumeComponent> components = new(); public T Add<T>(bool overrides = false) where T : VolumeComponent => null; }
  public class Volume : MonoBehaviour { public bool isGlobal; public VolumeProfile sharedProfile; }
}
namespace UnityEngine.Rendering.Universal {
  public enum RenderingMode { Forward, Deferred, ForwardPlus }
  public class UniversalRendererData : ScriptableObject { public RenderingMode renderingMode; }
  public class UniversalRenderPipelineAsset : RenderPipelineAsset { public int maxAdditionalLightsCount, msaaSampleCount; public bool supportsHDR; public float renderScale, shadowDistance; public int shadowCascadeCount, mainLightShadowmapResolution; public static UniversalRenderPipelineAsset Create(UniversalRendererData d = null) => null; protected override RenderPipeline CreatePipeline() => null; }
  public class UniversalAdditionalCameraData : MonoBehaviour { public bool renderPostProcessing; }
  public static class CameraExtensions { public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera c) => null; }
  public enum TonemappingMode { None, Neutral, ACES }
  public class Bloom : VolumeComponent { public VolumeParameter<float> intensity, threshold, scatter; }
  public class Tonemapping : VolumeComponent { public VolumeParameter<TonemappingMode> mode; }
  public class Vignette : VolumeComponent { public VolumeParameter<float> intensity; }
  public class ColorAdjustments : VolumeComponent { public VolumeParameter<float> postExposure, contrast, saturation; }
  public class SplitToning : VolumeComponent { public VolumeParameter<Color> shadows, highlights; }
}
