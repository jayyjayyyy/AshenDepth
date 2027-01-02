// Everything that glows or marks the floor: rings, warnings, sparks, bolts and ghosts. Colour, a texture and nothing else.
Shader "Ashen/Fx" {
  Properties { _Color ("Color", Color) = (1,1,1,1) _MainTex ("Texture", 2D) = "white" {} [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Add (1) or cover (10)", Float) = 1 [Toggle] _ZWrite ("Hides what is behind", Float) = 0 }
  SubShader {
    Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
    Blend SrcAlpha [_Dst] ZWrite [_ZWrite] Cull Off
    Pass {
      HLSLPROGRAM
      #pragma vertex vert
      #pragma fragment frag
      #include "UnityCG.cginc"
      sampler2D _MainTex; float4 _Color;
      struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
      struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
      v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
      float4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Color * i.color; }
      ENDHLSL
    }
  }
}
