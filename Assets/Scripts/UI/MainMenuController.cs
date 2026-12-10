using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ColorFun.Core;

namespace ColorFun.UI
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("UI Buttons")]
        [SerializeField] private Button playBtn;
        [SerializeField] private Button multiplayerBtn;
        [SerializeField] private Button soundBtn;

        [Header("Audio")]
        [SerializeField] private AudioSource menuVideoAudioSource;

        [SerializeField] private string characterSelectSceneName = "CharacterSelect";

        private void Awake()
        {
            if (menuVideoAudioSource == null)
            {
                var videoPlayerObj = GameObject.Find("MenuVideoPlayer");
                if (videoPlayerObj != null)
                {
                    menuVideoAudioSource = videoPlayerObj.GetComponent<AudioSource>();
                }
            }

            if (playBtn != null)
                playBtn.onClick.AddListener(OnPlayClicked);

            if (multiplayerBtn != null)
                multiplayerBtn.onClick.AddListener(OnMultiplayerClicked);

            if (soundBtn != null)
                soundBtn.onClick.AddListener(OnSoundClicked);
        }

        public void OnPlayClicked()
        {
            GameSessionConfig.IsMultiplayer = false;
            SceneManager.LoadScene(characterSelectSceneName);
        }

        public void OnMultiplayerClicked()
        {
            GameSessionConfig.IsMultiplayer = true;
            SceneManager.LoadScene(characterSelectSceneName);
        }

        public void OnSoundClicked()
        {
            if (menuVideoAudioSource != null)
            {
                menuVideoAudioSource.mute = !menuVideoAudioSource.mute;
            }
        }
    }
}
