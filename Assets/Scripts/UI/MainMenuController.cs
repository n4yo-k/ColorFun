using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;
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
        [SerializeField] private VideoPlayer menuVideoPlayer;
        [SerializeField] private AudioSource menuVideoAudioSource;

        [SerializeField] private string characterSelectSceneName = "CharacterSelect";

        private void Awake()
        {
            if (menuVideoPlayer == null || menuVideoAudioSource == null)
            {
                var videoPlayerObj = GameObject.Find("MenuVideoPlayer");
                if (videoPlayerObj != null)
                {
                    if (menuVideoPlayer == null)
                        menuVideoPlayer = videoPlayerObj.GetComponent<VideoPlayer>();
                    if (menuVideoAudioSource == null)
                        menuVideoAudioSource = videoPlayerObj.GetComponent<AudioSource>();
                }
            }

            if (menuVideoPlayer != null && menuVideoAudioSource == null)
                menuVideoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;

            if (menuVideoAudioSource != null)
                menuVideoAudioSource.mute = GameSessionConfig.IsAudioMuted;
            else if (menuVideoPlayer != null)
                menuVideoPlayer.SetDirectAudioMute(0, GameSessionConfig.IsAudioMuted);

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
                GameSessionConfig.IsAudioMuted = menuVideoAudioSource.mute;
            }
            else if (menuVideoPlayer != null)
            {
                bool mute = !menuVideoPlayer.GetDirectAudioMute(0);
                menuVideoPlayer.SetDirectAudioMute(0, mute);
                GameSessionConfig.IsAudioMuted = mute;
            }
        }
    }
}
