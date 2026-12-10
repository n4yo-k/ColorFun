using System.Collections;
using Fusion;
using UnityEngine;
using ColorFun.Networking;

namespace ColorFun.Core
{
    public class GameCharacterSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject[] characterPrefabs;
        [SerializeField] private Transform[] spawnPoints;

        private IEnumerator Start()
        {
            if (characterPrefabs == null || characterPrefabs.Length == 0)
            {
                Debug.LogError("[GameCharacterSpawner] Asigna los cinco prefabs de personaje en el Inspector.", this);
                yield break;
            }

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

                yield return null;
                GameManagerNetworked gameManager = GameManagerNetworked.Instance
                    ?? FindAnyObjectByType<GameManagerNetworked>();
                if (gameManager == null)
                {
                    Debug.LogError("[GameCharacterSpawner] No se encontró GameManagerNetworked para iniciar la partida Solo.", this);
                    yield break;
                }

                gameManager.HostStartMatch();
                yield break;
            }

            var runner = FindFirstObjectByType<NetworkRunner>();
            if (runner != null && runner.IsServer)
            {
                var players = FindObjectsByType<CharacterSelectNetworkPlayer>(FindObjectsSortMode.None);
                if (players.Length == 0)
                {
                    Debug.LogError("[GameCharacterSpawner] La sesión no tiene jugadores de selección sincronizados.", this);
                    yield break;
                }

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
                    else
                    {
                        Debug.LogError($"[GameCharacterSpawner] El prefab {characterPrefabs[charIdx].name} no tiene NetworkBehaviour.", this);
                    }
                }
            }
            else
            {
                Debug.LogError("[GameCharacterSpawner] La partida Multijugador requiere una sesión Photon Fusion activa.", this);
            }

            yield break;
        }
    }
}
