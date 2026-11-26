using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Biomes;

namespace ColorFun.PowerUps
{
    /// <summary>
    /// Generador de orbes de Power-Ups controlado autoritativamente por el Host.
    /// Spawnea orbes en casillas neutrales durante la fase de Respiro.
    /// </summary>
    public class PowerUpSpawnerNetworked : NetworkBehaviour
    {
        private static readonly PowerUpType[] AcidPowerUps =
        {
            PowerUpType.IndustrialBlower,
            PowerUpType.SlimeBomb,
            PowerUpType.TileOverrideHack,
            PowerUpType.SpeedFruit
        };

        private static readonly PowerUpType[] LavaPowerUps =
        {
            PowerUpType.GiantBounceHammer,
            PowerUpType.DisplacementLaser,
            PowerUpType.SpeedFruit,
            PowerUpType.SlowdownCannon
        };

        private static readonly PowerUpType[] AbyssPowerUps =
        {
            PowerUpType.RepulsorMagnet,
            PowerUpType.DisplacementLaser,
            PowerUpType.TileOverrideHack,
            PowerUpType.SlowdownCannon
        };

        [Header("References")]
        [SerializeField] private TileGridNetworked grid;
        [SerializeField] private PowerUpOrbNetworked orbPrefab;

        [Header("Spawn Settings")]
        [SerializeField] private int orbsPerRound = 3;
        [SerializeField] private List<PowerUpOrbNetworked> activeOrbs = new List<PowerUpOrbNetworked>();

        public void SpawnRoundPowerUps()
        {
            if (!Object.HasStateAuthority || grid == null) return;

            // Limpia orbes anteriores
            ClearAllOrbs();

            var availableTiles = new List<TileController>();
            foreach (var tile in grid.Tiles)
            {
                if (tile != null && tile.IsPhysicallyActive)
                {
                    availableTiles.Add(tile);
                }
            }

            if (availableTiles.Count == 0) return;

            List<int> shuffledIndices = new List<int>();
            for (int i = 0; i < availableTiles.Count; i++) shuffledIndices.Add(i);
            for (int i = 0; i < shuffledIndices.Count; i++)
            {
                int r = Random.Range(i, shuffledIndices.Count);
                int tmp = shuffledIndices[i];
                shuffledIndices[i] = shuffledIndices[r];
                shuffledIndices[r] = tmp;
            }

            int spawnCount = Mathf.Min(orbsPerRound, availableTiles.Count);
            for (int i = 0; i < spawnCount; i++)
            {
                var tile = availableTiles[shuffledIndices[i]];
                Vector3 spawnPos = tile.transform.position + Vector3.up * 0.5f;

                PowerUpType randomType = GetBiomePowerUp();

                PowerUpOrbNetworked orbObj;
                if (orbPrefab != null)
                {
                    orbObj = Instantiate(orbPrefab, spawnPos, Quaternion.identity);
                }
                else
                {
                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = $"PowerUpOrb_{randomType}";
                    go.transform.position = spawnPos;
                    go.transform.localScale = Vector3.one * 0.65f;
                    go.GetComponent<Collider>().isTrigger = true;
                    orbObj = go.AddComponent<PowerUpOrbNetworked>();
                }

                orbObj.Initialize(randomType, spawnPos);
                activeOrbs.Add(orbObj);
            }
        }

        private PowerUpType GetBiomePowerUp()
        {
            BiomeType biome = BiomeManager.Instance != null
                ? BiomeManager.Instance.CurrentBiome
                : BiomeType.ToxicAcid;

            PowerUpType[] biomePowerUps = biome switch
            {
                BiomeType.ScorchingLava => LavaPowerUps,
                BiomeType.CosmicAbyss => AbyssPowerUps,
                _ => AcidPowerUps
            };

            return biomePowerUps[Random.Range(0, biomePowerUps.Length)];
        }

        public void ClearAllOrbs()
        {
            foreach (var orb in activeOrbs)
            {
                if (orb != null) Destroy(orb.gameObject);
            }
            activeOrbs.Clear();
        }
    }
}
