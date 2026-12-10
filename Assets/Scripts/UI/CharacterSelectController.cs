using System;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ColorFun.Core;
using ColorFun.Networking;

namespace ColorFun.UI
{
    public class CharacterSelectController : MonoBehaviour
    {
        private enum LobbyPlayMode
        {
            Solo,
            Multiplayer
        }

        private enum LobbyNetworkRole
        {
            Host,
            Client
        }

        [Header("3D Character Display")]
        [SerializeField] private Transform previewSpawnPoint;
        [SerializeField] private GameObject[] characterPrefabs;

        [Header("Character Selection UI")]
        [SerializeField] private Button[] characterButtons;
        [SerializeField] private Text selectedCharacterText;

        [Header("Solo Mode UI")]
        [SerializeField] private GameObject soloPanel;
        [SerializeField] private Button soloPlayButton;

        [Header("Multiplayer Mode UI")]
        [SerializeField] private GameObject multiplayerPanel;
        [SerializeField] private InputField roomNameInput;
        [SerializeField] private Button hostButton;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button readyStartButton;
        [SerializeField] private Dropdown mapDropdown;
        [SerializeField] private Text multiplayerStatusText;

        [Header("Networking")]
        [SerializeField] private NetworkObject networkPlayerPrefab;

        [SerializeField] private int sampleSceneBuildIndex = 2;

        private GameObject _currentPreview;
        private NetworkRunner _runner;
        private readonly Dictionary<PlayerRef, CharacterSelectNetworkPlayer> _networkPlayers = new();

        private void Start()
        {
            bool isMulti = GameSessionConfig.IsMultiplayer;

            if (soloPanel != null) soloPanel.SetActive(!isMulti);
            if (multiplayerPanel != null) multiplayerPanel.SetActive(isMulti);

            for (int i = 0; i < characterButtons.Length; i++)
            {
                int idx = i;
                if (characterButtons[i] != null)
                    characterButtons[i].onClick.AddListener(() => SelectCharacter(idx));
            }

            if (soloPlayButton != null)
            {
                soloPlayButton.interactable = false;
                soloPlayButton.onClick.AddListener(OnSoloPlayClicked);
            }

            if (hostButton != null)
                hostButton.onClick.AddListener(() =>
                    StartMultiplayer(LobbyPlayMode.Multiplayer, LobbyNetworkRole.Host));
            if (joinButton != null)
                joinButton.onClick.AddListener(() =>
                    StartMultiplayer(LobbyPlayMode.Multiplayer, LobbyNetworkRole.Client));
            if (readyStartButton != null)
            {
                readyStartButton.interactable = false;
                readyStartButton.onClick.AddListener(OnReadyOrStartClicked);
            }

            if (mapDropdown != null)
            {
                mapDropdown.ClearOptions();
                mapDropdown.AddOptions(new List<string>(GameSessionConfig.MapNames));
                mapDropdown.value = GameSessionConfig.SelectedMapIndex;
                mapDropdown.onValueChanged.AddListener(idx => GameSessionConfig.SelectedMapIndex = idx);
            }

            SelectCharacter(0);
        }

        public void SelectCharacter(int index)
        {
            if (characterPrefabs == null || index < 0 || index >= characterPrefabs.Length)
                return;

            GameSessionConfig.SelectedCharacterIndex = index;

            if (_currentPreview != null)
                Destroy(_currentPreview);

            if (characterPrefabs[index] != null && previewSpawnPoint != null)
            {
                _currentPreview = Instantiate(characterPrefabs[index], previewSpawnPoint.position, previewSpawnPoint.rotation);
                var netObj = _currentPreview.GetComponent<NetworkObject>();
                if (netObj != null) Destroy(netObj);
            }

            if (selectedCharacterText != null && index < GameSessionConfig.CharacterNames.Length)
                selectedCharacterText.text = GameSessionConfig.CharacterNames[index];

            if (!GameSessionConfig.IsMultiplayer && soloPlayButton != null)
                soloPlayButton.interactable = true;

            if (_runner != null && _runner.IsRunning)
            {
                if (_networkPlayers.TryGetValue(_runner.LocalPlayer, out var netPlayer))
                {
                    netPlayer.RPC_SelectCharacter(index);
                }
            }
        }

        private void OnSoloPlayClicked()
        {
            SceneManager.LoadScene(sampleSceneBuildIndex);
        }

        private async void StartMultiplayer(LobbyPlayMode playMode, LobbyNetworkRole role)
        {
            if (playMode != LobbyPlayMode.Multiplayer)
                return;
            StartMultiplayerSession();
        }

        public void StartMultiplayerSession()
        {
            string room = roomNameInput != null && !string.IsNullOrWhiteSpace(roomNameInput.text)
                ? roomNameInput.text.Trim()
                : GameSessionConfig.RoomName;
            GameSessionConfig.RoomName = room;

            if (multiplayerStatusText != null)
                multiplayerStatusText.text = $"Sala lista: {room}";
            if (readyStartButton != null)
                readyStartButton.interactable = true;
        }

        private void OnReadyOrStartClicked()
        {
            SceneManager.LoadScene(sampleSceneBuildIndex);
        }
    }
}
