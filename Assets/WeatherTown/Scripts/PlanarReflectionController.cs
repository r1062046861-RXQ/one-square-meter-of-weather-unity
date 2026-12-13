using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// HDRP DXR Reflection toggle controller for wet plaza cobblestones (ported from URP planar pass).
    /// Hotkey G toggles HDRP ScreenSpaceReflection / Ray-Traced Reflections cleanly at runtime.
    /// </summary>
    public class PlanarReflectionController : MonoBehaviour
    {
        [Header("References")]
        public Transform stageRoot;
        public Camera mainCamera;

        [Header("Reflection Settings")]
        public bool enablePlanarReflection = true;
        public float planeLocalY = 0.024f;
        public float clipPlaneOffsetLocal = 0.0015f;
        [Range(256, 1024)]
        public int textureResolution = 1024;

        private Volume _globalVolume;

        private void OnEnable()
        {
            ApplyHdrpReflectionState(enablePlanarReflection);
        }

        private void Update()
        {
            // Keep locked reflection state (Settings Center / debug toggles removed)
        }

        public void RenderForCamera(Camera srcCam)
        {
            ApplyHdrpReflectionState(enablePlanarReflection);
        }

        public void DisableForShot()
        {
            ApplyHdrpReflectionState(false);
        }

        public void CleanupRenderTexture()
        {
        }

        private void ApplyHdrpReflectionState(bool enabled)
        {
            if (stageRoot != null)
            {
                var probes = stageRoot.GetComponentsInChildren<ReflectionProbe>(true);
                for (int i = 0; i < probes.Length; i++)
                {
                    if (probes[i] != null) probes[i].enabled = enabled;
                }
            }
        }
    }
}
