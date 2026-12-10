using System.Collections.Generic;
using UnityEngine;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class AudioManager : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const float CueDuration = 0.42f;

        [SerializeField] private AudioSource audioSource;
        [SerializeField, Range(0f, 1f)] private float proceduralVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float abyssAmbientVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float floatingIslandsAmbientVolume = 0.2f;

        private readonly Dictionary<MapMechanicType, AudioClip> _proceduralClips =
            new Dictionary<MapMechanicType, AudioClip>();
        private AudioClip _proceduralSizzleClip;
        private AudioClip _proceduralIceJumpClip;
        private AudioClip _proceduralAcidBubbleClip;
        private AudioClip _proceduralTrampolineBounceClip;
        private AudioClip _proceduralAbyssAmbientClip;
        private AudioClip _proceduralCyberImpactClip;
        private AudioClip _proceduralWindGustClip;
        private AudioClip _proceduralNeonPulseClip;
        private AudioClip _proceduralFloatingIslandsAmbientClip;
        private AudioClip _proceduralFloatingIslandsJumpWindClip;
        private AudioSource _abyssAmbientSource;
        private AudioSource _floatingIslandsAmbientSource;

        private void Awake()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        public void PlayMapCue(MapThemeData theme)
        {
            if (theme == null) return;
            PlayMapCue(theme.specialMechanic, theme.mapStartClip);
        }

        public void PlayMapCue(MapMechanicType mechanic, AudioClip overrideClip = null)
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el sonido del mapa.", this);
                return;
            }

            AudioClip clip = overrideClip != null ? overrideClip : GetProceduralClip(mechanic);
            if (clip == null)
            {
                Debug.LogError($"[AudioManager] No se pudo crear el sonido para {mechanic}.", this);
                return;
            }

            audioSource.PlayOneShot(clip, overrideClip != null ? 1f : proceduralVolume);
        }

        public void PlayLavaSizzle(AudioClip overrideClip = null)
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el siseo de lava.", this);
                return;
            }

            AudioClip clip = overrideClip != null ? overrideClip : GetProceduralSizzle();
            audioSource.PlayOneShot(clip, overrideClip != null ? 1f : proceduralVolume);
        }

        public void PlayIceJump(AudioClip overrideClip = null)
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el salto de hielo.", this);
                return;
            }

            AudioClip clip = overrideClip != null ? overrideClip : GetProceduralIceJump();
            audioSource.PlayOneShot(clip, overrideClip != null ? 1f : proceduralVolume);
        }

        public void PlayAcidBubble()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el burbujeo de ácido.", this);
                return;
            }

            audioSource.PlayOneShot(GetProceduralAcidBubble(), proceduralVolume);
        }

        public void PlayTrampolineBounce()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el rebote del trampolín.", this);
                return;
            }

            if (_proceduralTrampolineBounceClip == null)
            {
                const float duration = 0.3f;
                int sampleCount = Mathf.CeilToInt(SampleRate * duration);
                float[] samples = new float[sampleCount];
                float phase = 0f;
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)SampleRate;
                    float normalized = t / duration;
                    float frequency = Mathf.Lerp(190f, 520f, normalized);
                    phase += 2f * Mathf.PI * frequency / SampleRate;
                    float envelope = Mathf.Pow(1f - normalized, 2.4f) *
                                     Mathf.Min(1f, normalized * 24f);
                    float tone = Mathf.Sin(phase) * 0.72f +
                                 Mathf.Sin(phase * 2.03f) * 0.2f +
                                 Mathf.Sin(phase * 3.97f) * 0.08f;
                    samples[i] = Mathf.Clamp(tone * envelope, -1f, 1f);
                }

                _proceduralTrampolineBounceClip = AudioClip.Create(
                    "Trampoline_Cosmic_Bounce", sampleCount, 1, SampleRate, false);
                _proceduralTrampolineBounceClip.SetData(samples, 0);
            }

            audioSource.PlayOneShot(_proceduralTrampolineBounceClip, proceduralVolume);
        }

        public void SetAbyssAmbient(bool active)
        {
            if (!active)
            {
                if (_abyssAmbientSource != null)
                    _abyssAmbientSource.Stop();
                return;
            }

            if (_abyssAmbientSource == null)
            {
                GameObject ambientObject = new GameObject("Abyss_Ambient_Audio");
                ambientObject.transform.SetParent(transform, false);
                _abyssAmbientSource = ambientObject.AddComponent<AudioSource>();
                _abyssAmbientSource.playOnAwake = false;
                _abyssAmbientSource.loop = true;
                _abyssAmbientSource.spatialBlend = 0f;
                _abyssAmbientSource.volume = abyssAmbientVolume;
                _abyssAmbientSource.clip = GetProceduralAbyssAmbient();
            }

            if (!_abyssAmbientSource.isPlaying)
                _abyssAmbientSource.Play();
        }

        public void SetFloatingIslandsAmbient(bool active, AudioClip overrideClip = null)
        {
            if (!active)
            {
                if (_floatingIslandsAmbientSource != null)
                    _floatingIslandsAmbientSource.Stop();
                return;
            }

            if (_floatingIslandsAmbientSource == null)
            {
                GameObject ambientObject = new GameObject("Floating_Islands_Ambient_Audio");
                ambientObject.transform.SetParent(transform, false);
                _floatingIslandsAmbientSource = ambientObject.AddComponent<AudioSource>();
                _floatingIslandsAmbientSource.playOnAwake = false;
                _floatingIslandsAmbientSource.loop = true;
                _floatingIslandsAmbientSource.spatialBlend = 0f;
                _floatingIslandsAmbientSource.volume = floatingIslandsAmbientVolume;
                _floatingIslandsAmbientSource.clip = overrideClip != null
                    ? overrideClip
                    : GetProceduralFloatingIslandsAmbient();
            }

            if (!_floatingIslandsAmbientSource.isPlaying)
                _floatingIslandsAmbientSource.Play();
        }

        public void PlayCyberSweeperImpact()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el impacto de los Sweepers.", this);
                return;
            }

            if (_proceduralCyberImpactClip == null)
            {
                const float duration = 0.22f;
                int sampleCount = Mathf.CeilToInt(SampleRate * duration);
                float[] samples = new float[sampleCount];
                uint noiseState = 271828183u;
                float phase = 0f;
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)SampleRate;
                    float normalized = t / duration;
                    float frequency = Mathf.Lerp(740f, 165f, normalized);
                    phase += 2f * Mathf.PI * frequency / SampleRate;
                    noiseState = noiseState * 1664525u + 1013904223u;
                    float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                    float envelope = Mathf.Pow(1f - normalized, 7f) *
                                     Mathf.Min(1f, normalized * 120f);
                    float metallicHit = Mathf.Sin(phase) * 0.64f +
                                        Mathf.Sin(phase * 2.73f) * 0.2f +
                                        noise * 0.24f;
                    samples[i] = Mathf.Clamp(metallicHit * envelope, -1f, 1f);
                }

                _proceduralCyberImpactClip = AudioClip.Create(
                    "Cyber_Sweeper_Metal_Impact", sampleCount, 1, SampleRate, false);
                _proceduralCyberImpactClip.SetData(samples, 0);
            }

            audioSource.PlayOneShot(_proceduralCyberImpactClip, proceduralVolume);
        }

        public void PlayWindGust(AudioClip overrideClip = null)
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el vendaval.", this);
                return;
            }

            AudioClip clip = overrideClip != null ? overrideClip : GetProceduralWindGust();
            audioSource.PlayOneShot(clip, overrideClip != null ? 1f : proceduralVolume);
        }

        public void PlayNeonDiscoPulse()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para reproducir el pulso de neón.", this);
                return;
            }

            if (_proceduralNeonPulseClip == null)
            {
                const float duration = 0.24f;
                int sampleCount = Mathf.CeilToInt(SampleRate * duration);
                float[] samples = new float[sampleCount];
                float phase = 0f;
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)SampleRate;
                    float normalized = t / duration;
                    float frequency = Mathf.Lerp(920f, 520f, normalized);
                    phase += 2f * Mathf.PI * frequency / SampleRate;
                    float envelope = Mathf.Pow(1f - normalized, 2.8f) *
                                     Mathf.Min(1f, normalized * 90f);
                    float tone = Mathf.Sin(phase) * 0.72f +
                                 Mathf.Sin(phase * 2.02f) * 0.2f;
                    samples[i] = Mathf.Clamp(tone * envelope, -1f, 1f);
                }

                _proceduralNeonPulseClip = AudioClip.Create(
                    "Neon_Disco_Synth_Pulse", sampleCount, 1, SampleRate, false);
                _proceduralNeonPulseClip.SetData(samples, 0);
            }

            audioSource.PlayOneShot(_proceduralNeonPulseClip, proceduralVolume);
        }

        public void PlayFloatingIslandsJumpWind(AudioClip overrideClip = null)
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                Debug.LogError("[AudioManager] Falta AudioSource para el viento del salto.", this);
                return;
            }

            AudioClip clip = overrideClip != null
                ? overrideClip
                : GetProceduralFloatingIslandsJumpWind();
            audioSource.PlayOneShot(clip, overrideClip != null ? 1f : proceduralVolume);
        }

        private AudioClip GetProceduralAbyssAmbient()
        {
            if (_proceduralAbyssAmbientClip != null) return _proceduralAbyssAmbientClip;

            const float duration = 2f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float pulse = 0.38f + 0.62f *
                    (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.5f * t));
                float lowTone = Mathf.Sin(2f * Mathf.PI * 41f * t) * 0.62f;
                float subTone = Mathf.Sin(2f * Mathf.PI * 53f * t) * 0.27f;
                float overtone = Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.11f;
                samples[i] = Mathf.Clamp((lowTone + subTone + overtone) * pulse * 0.55f, -1f, 1f);
            }

            _proceduralAbyssAmbientClip = AudioClip.Create(
                "Abyss_Gravitational_Pulse", sampleCount, 1, SampleRate, false);
            _proceduralAbyssAmbientClip.SetData(samples, 0);
            return _proceduralAbyssAmbientClip;
        }

        private AudioClip GetProceduralFloatingIslandsAmbient()
        {
            if (_proceduralFloatingIslandsAmbientClip != null)
                return _proceduralFloatingIslandsAmbientClip;

            const float duration = 2.4f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float pulse = 0.86f + 0.14f *
                    Mathf.Sin(2f * Mathf.PI * (1f / duration) * t);
                float tone = Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.48f +
                             Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.31f +
                             Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.16f +
                             Mathf.Sin(2f * Mathf.PI * 330f * t) * 0.05f;
                samples[i] = Mathf.Clamp(tone * pulse * 0.42f, -1f, 1f);
            }

            _proceduralFloatingIslandsAmbientClip = AudioClip.Create(
                "Floating_Islands_Mystic_Ambient", sampleCount, 1, SampleRate, false);
            _proceduralFloatingIslandsAmbientClip.SetData(samples, 0);
            return _proceduralFloatingIslandsAmbientClip;
        }

        private AudioClip GetProceduralFloatingIslandsJumpWind()
        {
            if (_proceduralFloatingIslandsJumpWindClip != null)
                return _proceduralFloatingIslandsJumpWindClip;

            const float duration = 0.38f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            uint noiseState = 48392017u;
            float filteredNoise = 0f;
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float normalized = t / duration;
                noiseState = noiseState * 1664525u + 1013904223u;
                float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                filteredNoise = Mathf.Lerp(filteredNoise, noise, 0.16f);
                float frequency = Mathf.Lerp(260f, 760f, normalized);
                phase += 2f * Mathf.PI * frequency / SampleRate;
                float envelope = Mathf.Sin(normalized * Mathf.PI);
                float whoosh = filteredNoise * 0.72f + Mathf.Sin(phase) * 0.28f;
                samples[i] = Mathf.Clamp(whoosh * envelope * 0.8f, -1f, 1f);
            }

            _proceduralFloatingIslandsJumpWindClip = AudioClip.Create(
                "Floating_Islands_Jump_Wind", sampleCount, 1, SampleRate, false);
            _proceduralFloatingIslandsJumpWindClip.SetData(samples, 0);
            return _proceduralFloatingIslandsJumpWindClip;
        }

        private AudioClip GetProceduralAcidBubble()
        {
            if (_proceduralAcidBubbleClip != null) return _proceduralAcidBubbleClip;

            const int sampleRate = 22050;
            const float duration = 0.38f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            uint noiseState = 327191u;
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float normalized = t / duration;
                float frequency = Mathf.Lerp(260f, 78f, normalized);
                phase += 2f * Mathf.PI * frequency / sampleRate;
                noiseState = noiseState * 1664525u + 1013904223u;
                float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                float pulse = 0.45f + 0.55f * Mathf.Max(0f, Mathf.Sin(normalized * Mathf.PI * 5f));
                float envelope = Mathf.Pow(1f - normalized, 2.2f) * Mathf.Min(1f, normalized * 32f);
                float bubble = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 1.83f) * 0.18f + noise * 0.16f;
                samples[i] = Mathf.Clamp(bubble * pulse * envelope, -1f, 1f);
            }

            _proceduralAcidBubbleClip = AudioClip.Create("Acid_Viscous_Bubble", sampleCount, 1, sampleRate, false);
            _proceduralAcidBubbleClip.SetData(samples, 0);
            return _proceduralAcidBubbleClip;
        }

        private AudioClip GetProceduralIceJump()
        {
            if (_proceduralIceJumpClip != null) return _proceduralIceJumpClip;

            const int sampleRate = 22050;
            const float duration = 0.32f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            float phaseA = 0f;
            float phaseB = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float normalized = t / duration;
                float envelope = Mathf.Pow(1f - normalized, 3f) * Mathf.Min(1f, normalized * 45f);
                float frequencyA = Mathf.Lerp(1550f, 930f, normalized);
                float frequencyB = Mathf.Lerp(2280f, 1510f, normalized);
                phaseA += 2f * Mathf.PI * frequencyA / sampleRate;
                phaseB += 2f * Mathf.PI * frequencyB / sampleRate;
                float chime = Mathf.Sin(phaseA) * 0.58f + Mathf.Sin(phaseB) * 0.28f;
                samples[i] = Mathf.Clamp(chime * envelope, -1f, 1f);
            }

            _proceduralIceJumpClip = AudioClip.Create("Ice_Jump_Chime", sampleCount, 1, sampleRate, false);
            _proceduralIceJumpClip.SetData(samples, 0);
            return _proceduralIceJumpClip;
        }

        private AudioClip GetProceduralSizzle()
        {
            if (_proceduralSizzleClip != null) return _proceduralSizzleClip;

            const int sampleRate = 22050;
            const float duration = 0.48f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            uint noiseState = 1812433253u;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float normalized = t / duration;
                float envelope = Mathf.Pow(1f - normalized, 2.2f) * Mathf.Min(1f, normalized * 35f);
                noiseState = noiseState * 1664525u + 1013904223u;
                float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                float hiss = noise * 0.72f;
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 85f, normalized) * t) * 0.28f;
                samples[i] = Mathf.Clamp((hiss + tone) * envelope, -1f, 1f);
            }

            _proceduralSizzleClip = AudioClip.Create("Lava_Burn_Sizzle", sampleCount, 1, sampleRate, false);
            _proceduralSizzleClip.SetData(samples, 0);
            return _proceduralSizzleClip;
        }

        private AudioClip GetProceduralWindGust()
        {
            if (_proceduralWindGustClip != null) return _proceduralWindGustClip;

            const float duration = 3f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            uint noiseState = 29873421u;
            float filteredNoise = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Clamp01(t / 0.22f) *
                                 Mathf.Clamp01((duration - t) / 0.32f);
                noiseState = noiseState * 1664525u + 1013904223u;
                float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                filteredNoise = Mathf.Lerp(filteredNoise, noise, 0.075f);
                float modulation = 0.72f + 0.22f * Mathf.Sin(2f * Mathf.PI * 0.65f * t);
                float rumble = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.22f +
                               Mathf.Sin(2f * Mathf.PI * 91f * t) * 0.1f;
                samples[i] = Mathf.Clamp(
                    (filteredNoise * 0.75f + rumble) * modulation * envelope, -1f, 1f);
            }

            _proceduralWindGustClip = AudioClip.Create(
                "WindStorm_Gust", sampleCount, 1, SampleRate, false);
            _proceduralWindGustClip.SetData(samples, 0);
            return _proceduralWindGustClip;
        }

        private AudioClip GetProceduralClip(MapMechanicType mechanic)
        {
            if (_proceduralClips.TryGetValue(mechanic, out AudioClip existing) && existing != null)
                return existing;

            AudioClip generated = CreateProceduralClip(mechanic);
            _proceduralClips[mechanic] = generated;
            return generated;
        }

        private static AudioClip CreateProceduralClip(MapMechanicType mechanic)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * CueDuration);
            float[] samples = new float[sampleCount];
            float baseFrequency = mechanic switch
            {
                MapMechanicType.Lava => 115f,
                MapMechanicType.Ice => 620f,
                MapMechanicType.Acid => 260f,
                MapMechanicType.ElectricMesh => 880f,
                MapMechanicType.Trampoline => 330f,
                MapMechanicType.AbyssGravity => 90f,
                MapMechanicType.CyberSweepers => 520f,
                MapMechanicType.WindStorm => 190f,
                MapMechanicType.NeonDisco => 740f,
                MapMechanicType.FloatingIslands => 430f,
                _ => 440f
            };

            uint noiseState = (uint)((int)mechanic + 1) * 747796405u + 2891336453u;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float normalized = t / CueDuration;
                float envelope = Mathf.Min(1f, normalized * 14f) * Mathf.Pow(1f - normalized, 1.7f);
                float frequency = baseFrequency * (1f + 0.35f * (1f - normalized));
                float phase = 2f * Mathf.PI * frequency * t;
                float tone = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2.01f) * 0.2f;

                if (mechanic == MapMechanicType.ElectricMesh || mechanic == MapMechanicType.WindStorm)
                {
                    noiseState = noiseState * 1664525u + 1013904223u;
                    float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                    tone = tone * 0.55f + noise * 0.18f;
                }

                if (mechanic == MapMechanicType.Trampoline || mechanic == MapMechanicType.FloatingIslands)
                    tone *= 0.5f + 0.5f * Mathf.Sin(normalized * Mathf.PI);

                samples[i] = Mathf.Clamp(tone * envelope, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create($"MapCue_{mechanic}", sampleCount, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (AudioClip clip in _proceduralClips.Values)
            {
                if (clip != null) Destroy(clip);
            }
            _proceduralClips.Clear();
            if (_proceduralSizzleClip != null) Destroy(_proceduralSizzleClip);
            if (_proceduralIceJumpClip != null) Destroy(_proceduralIceJumpClip);
            if (_proceduralAcidBubbleClip != null) Destroy(_proceduralAcidBubbleClip);
            if (_proceduralTrampolineBounceClip != null) Destroy(_proceduralTrampolineBounceClip);
            if (_proceduralAbyssAmbientClip != null) Destroy(_proceduralAbyssAmbientClip);
            if (_proceduralCyberImpactClip != null) Destroy(_proceduralCyberImpactClip);
            if (_proceduralWindGustClip != null) Destroy(_proceduralWindGustClip);
            if (_proceduralNeonPulseClip != null) Destroy(_proceduralNeonPulseClip);
            if (_proceduralFloatingIslandsAmbientClip != null) Destroy(_proceduralFloatingIslandsAmbientClip);
            if (_proceduralFloatingIslandsJumpWindClip != null) Destroy(_proceduralFloatingIslandsJumpWindClip);
        }
    }
}
