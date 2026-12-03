using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.PowerUps
{
    /// <summary>
    /// Spawner autoritativo de Power-Ups y Orbes de Ectoplasma sobre la arena.
    /// Usa estrictamente Runner.Spawn / Runner.Despawn con prefabs serializados.
    /// </summary>
    public class PowerUpSpawnerNetworked : NetworkBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private TileGridNetworked tileGrid;

        [Header("Networked Prefabs (Asignar en Inspector)")]
        [SerializeField] private NetworkPrefabRef powerUpOrbPrefab;
        [SerializeField] private NetworkPrefabRef ectoplasmOrbPrefab;

        [Header("Power-Up Visual Prefabs (también disponibles localmente en clientes)")]
        [SerializeField] private GameObject blasterVisualPrefab;
        [SerializeField] private GameObject hammerVisualPrefab;
        [SerializeField] private GameObject venomVisualPrefab;

        [Header("Spawn Rules")]
        [SerializeField] private int powerUpsPerRound = 2;
        [SerializeField] private int ectoplasmOrbsPerRound = 4;
        [SerializeField] private float ectoplasmMinHeight = 2.2f;
        [SerializeField] private float ectoplasmMaxHeight = 5.5f;
        [SerializeField] private float ectoplasmArenaHalfExtent = 12f;

        private static readonly PowerUpType[] MvpPowerUps =
        {
            PowerUpType.IndustrialBlower,
            PowerUpType.BounceHammer,
            PowerUpType.SlimeBomb
        };

        private readonly List<NetworkObject> _spawnedObjects = new List<NetworkObject>();

        public override void Spawned()
        {
            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();
        }

        public void SpawnRoundEntities()
        {
            if (!Object.HasStateAuthority) return;

            ClearAllSpawnedEntities();
            SpawnPowerUpOrbs();
            SpawnEctoplasmOrbs();
        }

        public GameObject GetVisualPrefabFor(PowerUpType type)
        {
            return type switch
            {
                PowerUpType.IndustrialBlower => blasterVisualPrefab,
                PowerUpType.BounceHammer => hammerVisualPrefab,
                PowerUpType.SlimeBomb => venomVisualPrefab,
                _ => null
            };
        }

        private void SpawnPowerUpOrbs()
        {
            if (tileGrid == null || !powerUpOrbPrefab.IsValid) return;

            BiomeType activeBiome = GameManagerNetworked.Instance != null
                ? GameManagerNetworked.Instance.ActiveBiome
                : BiomeType.Lava;

            HashSet<TileController> usedTiles = new HashSet<TileController>();
            for (int i = 0; i < powerUpsPerRound; i++)
            {
                TileController tile = tileGrid.GetRandomActiveTile();
                if (tile == null || !usedTiles.Add(tile)) continue;

                Vector3 spawnPos = tile.transform.position + Vector3.up * 0.5f;
                PowerUpType chosenType = MvpPowerUps[Random.Range(0, MvpPowerUps.Length)];

                NetworkObject spawned = Runner.Spawn(powerUpOrbPrefab, spawnPos, Quaternion.identity);
                if (spawned == null) continue;

                if (spawned.TryGetComponent(out PowerUpOrbNetworked orb))
                {
                    orb.InitializeOnHost(chosenType, activeBiome, spawnPos);
                }

                _spawnedObjects.Add(spawned);
            }
        }

        private void SpawnEctoplasmOrbs()
        {
            if (!ectoplasmOrbPrefab.IsValid) return;

            for (int i = 0; i < ectoplasmOrbsPerRound; i++)
            {
                Vector3 spawnPos = new Vector3(
                    Random.Range(-ectoplasmArenaHalfExtent, ectoplasmArenaHalfExtent),
                    Random.Range(ectoplasmMinHeight, ectoplasmMaxHeight),
                    Random.Range(-ectoplasmArenaHalfExtent, ectoplasmArenaHalfExtent)
                );

                NetworkObject spawned = Runner.Spawn(ectoplasmOrbPrefab, spawnPos, Quaternion.identity);
                if (spawned != null)
                {
                    _spawnedObjects.Add(spawned);
                }
            }
        }

        public void ClearAllSpawnedEntities()
        {
            if (!Object.HasStateAuthority) return;

            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                NetworkObject netObj = _spawnedObjects[i];
                if (netObj != null && Runner != null)
                {
                    Runner.Despawn(netObj);
                }
            }
            _spawnedObjects.Clear();
        }
    }
}
