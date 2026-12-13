using UnityEngine;

namespace WeatherTown
{
    public class SkyPropGentleSway : MonoBehaviour
    {
        public float bobAmplitude = 0.08f;
        public float bobSpeed = 0.7f;
        public float tiltAmplitude = 1.6f;
        public float spinSpeed = 0f;
        public float phaseOffset = 0f;
        public bool externalOverride = false;

        private Vector3 _anchorLocalPos;
        private Quaternion _baseLocalRot;
        private float _elapsed;

        public void SyncAnchorFromTransform()
        {
            _anchorLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
        }

        private void Awake()
        {
            SyncAnchorFromTransform();
        }

        private void Update()
        {
            if (externalOverride) return;
            _elapsed += Time.deltaTime;
            float t = _elapsed + phaseOffset;

            Vector3 pos = _anchorLocalPos;
            pos.y += Mathf.Sin(t * bobSpeed) * bobAmplitude;
            transform.localPosition = pos;

            Quaternion sway = Quaternion.Euler(
                Mathf.Sin(t * bobSpeed * 0.65f) * tiltAmplitude * 0.5f,
                _elapsed * spinSpeed,
                Mathf.Cos(t * bobSpeed * 0.8f) * tiltAmplitude
            );
            transform.localRotation = _baseLocalRot * sway;
        }
    }
}
