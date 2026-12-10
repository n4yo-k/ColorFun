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
            GameObject[] currentCharacterPrefabs = BuildCurrentCharacterRoster();
            int defaultCharacterIndex = ResolveAvailableCharacterIndex(
                currentCharacterPrefabs, GameSessionConfig.DefaultCharacterIndex);
            if (defaultCharacterIndex < 0)
            {
                Debug.LogError("[GameCharacterSpawner] Asigna al menos un prefab vigente (Aqua, Denia, Mel o PR) en el Inspector.", this);
                yield break;
            }

            if (!GameSessionConfig.IsMultiplayer)
            {
                int idx = ResolveAvailableCharacterIndex(
                    currentCharacterPrefabs,
                    GameSessionConfig.NormalizeCharacterIndex(GameSessionConfig.SelectedCharacterIndex));
                if (idx < 0) idx = defaultCharacterIndex;
                GameSessionConfig.SelectedCharacterIndex = idx;

                Vector3 pos = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] != null)
                    ? spawnPoints[0].position
                    : Vector3.zero;
                Quaternion rot = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] != null)
                    ? spawnPoints[0].rotation
                    : Quaternion.identity;

                var go = Instantiate(currentCharacterPrefabs[idx], pos, rot);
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

            var runner = FindAnyObjectByType<NetworkRunner>();
            if (runner != null && runner.IsServer)
            {
                var players = FindObjectsByType<CharacterSelectNetworkPlayer>();
                if (players.Length == 0)
                {
                    Debug.LogError("[GameCharacterSpawner] La sesión no tiene jugadores de selección sincronizados.", this);
                    yield break;
                }

                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null || players[i].Object == null || !players[i].Object.IsValid)
                        continue;

                    int charIdx = ResolveAvailableCharacterIndex(
                        currentCharacterPrefabs,
                        GameSessionConfig.NormalizeCharacterIndex(players[i].SelectedCharacterIndex));
                    if (charIdx < 0) charIdx = defaultCharacterIndex;
                    players[i].SelectedCharacterIndex = charIdx;

                    Vector3 pos = (spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[i % spawnPoints.Length] != null)
                        ? spawnPoints[i % spawnPoints.Length].position
                        : new Vector3(i * 2f, 0f, 0f);

                    var netPrefab = currentCharacterPrefabs[charIdx].GetComponent<NetworkBehaviour>();
                    if (netPrefab != null)
                    {
                        runner.Spawn(netPrefab, pos, Quaternion.identity, players[i].Object.InputAuthority);
                    }
                    else
                    {
                        Debug.LogError($"[GameCharacterSpawner] El prefab vigente {currentCharacterPrefabs[charIdx].name} no tiene NetworkBehaviour.", this);
                    }
                }
            }
            else
            {
                Debug.LogError("[GameCharacterSpawner] La partida Multijugador requiere una sesión Photon Fusion activa.", this);
            }

            yield break;
        }

        private GameObject[] BuildCurrentCharacterRoster()
        {
            var roster = new GameObject[GameSessionConfig.CharacterNames.Length];
            if (characterPrefabs == null) return roster;

            for (int i = 0; i < characterPrefabs.Length; i++)
            {
                GameObject prefab = characterPrefabs[i];
                if (prefab == null) continue;

                int characterIndex = GameSessionConfig.FindCharacterIndex(prefab.name);
                if (characterIndex >= 0 && roster[characterIndex] == null)
                    roster[characterIndex] = prefab;
            }

            return roster;
        }

        private static int ResolveAvailableCharacterIndex(GameObject[] roster, int preferredIndex)
        {
            if (roster == null || roster.Length == 0) return -1;

            preferredIndex = GameSessionConfig.NormalizeCharacterIndex(preferredIndex);
            if (roster[preferredIndex] != null) return preferredIndex;

            int defaultIndex = GameSessionConfig.DefaultCharacterIndex;
            if (defaultIndex >= 0 && defaultIndex < roster.Length && roster[defaultIndex] != null)
                return defaultIndex;

            for (int i = 0; i < roster.Length; i++)
            {
                if (roster[i] != null) return i;
            }

            return -1;
        }
    }
}
