Shader "Custom/Outline Fill" {
  Properties {
    [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("ZTest", Float) = 8
    _OutlineColor("Outline Color", Color) = (1, 1, 1, 1)
    _OutlineWidth("Outline Width (px at 1080p)", Range(0, 10)) = 2
    _OffsetDir("Offset Direction", Vector) = (1, 0, 0, 0)
    _DepthPull("Depth Pull", Range(0, 0.05)) = 0.01
  }

  SubShader {
    Tags {
      "Queue" = "Transparent+110"
      "RenderType" = "Transparent"
      "DisableBatching" = "True"
    }

    Pass {
      Name "Fill"
      Cull Off
      ZTest [_ZTest]
      ZWrite Off
      Blend SrcAlpha OneMinusSrcAlpha
      ColorMask RGB

      Stencil {
        // Draw only where the stencil is 0: not inside the object mask (bit 0) and not on a held item
        // (bit 1, written by VotingSim/HeldItemStencil). Replaces the former Ref 1 / Comp NotEqual.
        Ref 0
        ReadMask 3
        Comp Equal
        Pass IncrSat
        WriteMask 1
      }

      CGPROGRAM
      #include "UnityCG.cginc"
      #pragma vertex vert
      #pragma fragment frag

      struct appdata {
        float4 vertex : POSITION;
        UNITY_VERTEX_INPUT_INSTANCE_ID
      };

      struct v2f {
        float4 position : SV_POSITION;
        UNITY_VERTEX_OUTPUT_STEREO
      };

      fixed4 _OutlineColor;
      float _OutlineWidth;
      float4 _OffsetDir;
      float _DepthPull;

      v2f vert(appdata input) {
        v2f output;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

        // Scaling the view position keeps the screen position and only moves depth toward the camera
        float3 viewPosition = UnityObjectToViewPos(input.vertex) * (1.0 - _DepthPull);
        float4 position = UnityViewToClipPos(viewPosition);

        float pixels = _OutlineWidth * _ScreenParams.y / 1080.0;
        position.xy += _OffsetDir.xy * pixels * 2.0 / _ScreenParams.xy * position.w;

        output.position = position;
        return output;
      }

      fixed4 frag(v2f input) : SV_Target {
        return _OutlineColor;
      }
      ENDCG
    }
  }
}
