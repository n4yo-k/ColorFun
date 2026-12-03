using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.PowerUps
{
    /// <summary>
    /// Orbe de Power-Up en red para el MVP (Soplador, Martillo, Slime).
    /// Soporta intercambio automático de prefab visual según el bioma activo (Lava vs Hielo).
    /// </summary>
    public class PowerUpOrbNetworked : NetworkBehaviour
    {
        [Header("Animation & Feedback")]
        [SerializeField] private float bobbingSpeed = 2.5f;
        [SerializeField] private float bobbingHeight = 0.25f;
        [SerializeField] private float rotationSpeed = 90f;
        [SerializeField] private GameObject collectVfxPrefab;

        [Header("Modular Visual Slots (Fallback si BiomeConfig no define prefab)")]
        [SerializeField] private Transform visualMountRoot;
        [SerializeField] private GameObject blasterVisualPrefab;
        [SerializeField] private GameObject hammerVisualPrefab;
        [SerializeField] private GameObject venomVisualPrefab;
        [SerializeField] private GameObject defaultBlowerVisual;
        [SerializeField] private GameObject defaultHammerVisual;
        [SerializeField] private GameObject defaultSlimeVisual;

        [Networked] public PowerUpType AssignedType { get; set; }
        [Networked] public BiomeType ActiveBiomeVisual { get; set; }
        [Networked] public NetworkBool IsCollected { get; set; }

        private Transform _visualMount;
        private GameObject _runtimeBiomeVisual;
        private ChangeDetector _changeDetector;

        public void InitializeOnHost(PowerUpType type, BiomeType biome, Vector3 spawnPosition)
        {
            AssignedType = type;
            ActiveBiomeVisual = biome;
            IsCollected = false;
            transform.position = spawnPosition;
            RefreshVisual();
        }

        public override void Spawned()
        {
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            RefreshVisual();
        }

        public override void Render()
        {
            if (_changeDetector != null)
            {
                foreach (var change in _changeDetector.DetectChanges(this))
                {
                    if (change == nameof(AssignedType) || change == nameof(ActiveBiomeVisual))
                    {
                        RefreshVisual();
                    }
                }
            }

            if (IsCollected) return;

            AnimateVisual();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!Object.HasStateAuthority || IsCollected) return;

            PlayerNetworkController player = other.GetComponentInParent<PlayerNetworkController>();
            if (player == null || !player.IsAlive) return;

            IsCollected = true;
            int charges = GetDefaultChargesFor(AssignedType);
            player.AssignPowerUp(AssignedType, charges);

            if (collectVfxPrefab != null)
            {
                Instantiate(collectVfxPrefab, transform.position, Quaternion.identity);
            }

            Runner.Despawn(Object);
        }

        private int GetDefaultChargesFor(PowerUpType type)
        {
            return type switch
            {
                PowerUpType.IndustrialBlower => 2,
                PowerUpType.BounceHammer => 1,
                PowerUpType.SlimeBomb => 1,
                _ => 0
            };
        }

        private void RefreshVisual()
        {
            if (_runtimeBiomeVisual != null)
            {
                Destroy(_runtimeBiomeVisual);
                _runtimeBiomeVisual = null;
            }

            if (defaultBlowerVisual != null) defaultBlowerVisual.SetActive(false);
            if (defaultHammerVisual != null) defaultHammerVisual.SetActive(false);
            if (defaultSlimeVisual != null) defaultSlimeVisual.SetActive(false);

            GameObject biomePrefab = ResolveBiomeVisualPrefab();
            if (biomePrefab != null)
            {
                _runtimeBiomeVisual = Instantiate(biomePrefab, GetVisualMount());
                _runtimeBiomeVisual.transform.localPosition = Vector3.zero;
                _runtimeBiomeVisual.transform.localRotation = Quaternion.identity;
                return;
            }

            switch (AssignedType)
            {
                case PowerUpType.IndustrialBlower:
                    if (defaultBlowerVisual != null) defaultBlowerVisual.SetActive(true);
                    break;
                case PowerUpType.BounceHammer:
                    if (defaultHammerVisual != null) defaultHammerVisual.SetActive(true);
                    break;
                case PowerUpType.SlimeBomb:
                    if (defaultSlimeVisual != null) defaultSlimeVisual.SetActive(true);
                    break;
            }
        }

        private GameObject ResolveBiomeVisualPrefab()
        {
            BiomeConfigSO config = GameManagerNetworked.Instance != null
                ? GameManagerNetworked.Instance.GetActiveBiomeConfig()
                : null;

            GameObject biomePrefab = config == null ? null : AssignedType switch
            {
                PowerUpType.IndustrialBlower => config.blowerVisualPrefab,
                PowerUpType.BounceHammer => config.hammerVisualPrefab,
                PowerUpType.SlimeBomb => config.slimeVisualPrefab,
                _ => null
            };

            if (biomePrefab != null) return biomePrefab;

            GameObject assignedPrefab = AssignedType switch
            {
                PowerUpType.IndustrialBlower => blasterVisualPrefab,
                PowerUpType.BounceHammer => hammerVisualPrefab,
                PowerUpType.SlimeBomb => venomVisualPrefab,
                _ => null
            };

            if (assignedPrefab != null) return assignedPrefab;

            PowerUpSpawnerNetworked spawner = FindAnyObjectByType<PowerUpSpawnerNetworked>();
            return spawner != null ? spawner.GetVisualPrefabFor(AssignedType) : null;
        }

        private Transform GetVisualMount()
        {
            if (visualMountRoot == null || visualMountRoot == transform || !visualMountRoot.IsChildOf(transform))
            {
                // Evita animar por accidente el objeto de red en prefabs antiguos.
                GameObject mount = new GameObject("VisualMount");
                visualMountRoot = mount.transform;
                visualMountRoot.SetParent(transform, false);
            }

            _visualMount = visualMountRoot;
            return _visualMount;
        }

        private void AnimateVisual()
        {
            Transform mount = _visualMount != null ? _visualMount : visualMountRoot;
            if (mount != null)
            {
                float yOffset = Mathf.Sin(Time.time * bobbingSpeed) * bobbingHeight;
                mount.localPosition = Vector3.up * (0.85f + yOffset);
                mount.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);
                return;
            }

            GameObject activeFallback = AssignedType switch
            {
                PowerUpType.IndustrialBlower => defaultBlowerVisual,
                PowerUpType.BounceHammer => defaultHammerVisual,
                PowerUpType.SlimeBomb => defaultSlimeVisual,
                _ => null
            };

            if (activeFallback != null)
            {
                float yOffset = Mathf.Sin(Time.time * bobbingSpeed) * bobbingHeight;
                activeFallback.transform.localPosition = Vector3.up * (0.85f + yOffset);
                activeFallback.transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);
            }
        }
    }
}
