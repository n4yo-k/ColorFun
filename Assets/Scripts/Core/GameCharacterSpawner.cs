using Fusion;
using UnityEngine;
using ColorFun.Networking;

namespace ColorFun.Core
{
    public class GameCharacterSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject[] characterPrefabs;
        [SerializeField] private Transform[] spawnPoints;

        private void Start()
        {
            if (characterPrefabs == null || characterPrefabs.Length == 0)
                return;

            if (!GameSessionConfig.IsMultiplayer)
            {
                int idx = Mathf.Clamp(GameSessionConfig.SelectedCharacterIndex, 0, characterPrefabs.Length - 1);
                Vector3 pos = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] != null)
                    ? spawnPoints[0].position
                    : Vector3.zero;
                Quaternion rot = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] != null)
                    ? spawnPoints[0].rotation
                    : Quaternion.identity;

                var go = Instantiate(characterPrefabs[idx], pos, rot);
                var netObj = go.GetComponent<NetworkObject>();
                if (netObj != null) Destroy(netObj);
                return;
            }

            var runner = FindFirstObjectByType<NetworkRunner>();
            if (runner != null && runner.IsServer)
            {
                var players = FindObjectsByType<CharacterSelectNetworkPlayer>(FindObjectsSortMode.None);
                for (int i = 0; i < players.Length; i++)
                {
                    int charIdx = Mathf.Clamp(players[i].SelectedCharacterIndex, 0, characterPrefabs.Length - 1);
                    Vector3 pos = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[i % spawnPoints.Length] != null)
                        ? spawnPoints[i % spawnPoints.Length].position
                        : new Vector3(i * 2f, 0f, 0f);

                    var netPrefab = characterPrefabs[charIdx].GetComponent<NetworkBehaviour>();
                    if (netPrefab != null)
                    {
                        runner.Spawn(netPrefab, pos, Quaternion.identity, players[i].Object.InputAuthority);
                    }
                }
            }
        }
    }
}
